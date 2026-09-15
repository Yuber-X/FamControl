using System.IO;
using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using Serilog;

namespace FAControl.Services.Importacion;

/// <summary>Un préstamo creado por la importación.</summary>
public sealed record PrestamoImportado(long PrestamoId, string Codigo);

/// <summary>Lo que dejó registrar un cliente con sus préstamos.</summary>
public sealed record ResultadoRegistroImportacion(
    long ClienteId,
    bool ClienteNuevo,
    IReadOnlyList<PrestamoImportado> Prestamos)
{
    /// <summary>Códigos de los préstamos existentes que se sobrescribieron (fueron a Reciclaje).</summary>
    public IReadOnlyList<string> Reemplazados { get; init; } = [];
}

/// <summary>
/// Falló un préstamo a mitad del registro. Cada préstamo se guarda en su propia
/// transacción, así que el cliente y los préstamos anteriores YA quedaron: la
/// excepción los trae (en orden) para que la pantalla los marque como
/// registrados y un reintento no los duplique.
/// </summary>
public sealed class RegistroImportacionParcialException(string mensaje, ResultadoRegistroImportacion parcial, Exception interna)
    : InvalidOperationException(mensaje, interna)
{
    public ResultadoRegistroImportacion Parcial { get; } = parcial;
}

/// <summary>
/// Un préstamo a importar que es IDÉNTICO a uno que el cliente ya tiene.
/// </summary>
/// <param name="Indice">Posición en la lista de préstamos a registrar.</param>
/// <param name="Cobros">Cobros vivos del existente: con uno o más no se puede sobrescribir.</param>
public sealed record DuplicadoImportacion(int Indice, long PrestamoId, string Codigo, int Cobros)
{
    public bool SePuedeSobrescribir => Cobros == 0;
}

/// <summary>
/// Importar préstamos (pedido del cliente 2026-09-14): leer un documento y
/// registrar lo revisado.
///
/// REGISTRAR USA LOS MISMOS SERVICIOS QUE LAS PANTALLAS. El cliente se crea con
/// <see cref="ClienteService"/> y cada préstamo con <see cref="PrestamoService"/>,
/// así que las validaciones, los códigos P-0001, la tabla de cuotas y la
/// auditoría salen idénticos a haberlos tecleado. Nada de INSERT por fuera.
///
/// NO ES UNA SOLA TRANSACCIÓN. Cada servicio tiene la suya. Si falla el segundo
/// préstamo de un cliente, el cliente y el primer préstamo ya quedaron creados;
/// el error lo dice con nombres, y al volver a registrar ese cliente se reconoce
/// por la cédula y no se duplica.
/// </summary>
public sealed class ImportacionService
{
    private readonly ExtractorTexto _extractor;
    private readonly ClienteService _clientes;
    private readonly ClienteRepository _clientesRepo;
    private readonly PrestamoService _prestamos;

    public ImportacionService(ExtractorTexto extractor, ClienteService clientes,
        ClienteRepository clientesRepo, PrestamoService prestamos)
    {
        _extractor = extractor;
        _clientes = clientes;
        _clientesRepo = clientesRepo;
        _prestamos = prestamos;
    }

    /// <summary>Lee el documento. Lanza <see cref="DocumentoNoReconocidoException"/> con la explicación.</summary>
    public async Task<ResultadoImportacion> LeerAsync(string ruta, FormatoImportacion formato, CancellationToken ct = default)
    {
        Exigir(Permisos.PrestamosCrear, "importar préstamos");

        if (formato == FormatoImportacion.Excel && PlantillaImportacion.EsPlantilla(ruta))
            return PlantillaImportacion.Leer(ruta);

        var texto = await _extractor.ExtraerAsync(ruta, formato, ct);
        var nombre = Path.GetFileName(ruta);

        ResultadoImportacion? segunda = null;
        if (texto.SegundaLectura is { } otroTexto)
        {
            try
            {
                segunda = LectorDocumentos.Leer(otroTexto, true, nombre);
            }
            catch (DocumentoNoReconocidoException)
            {
                // El segundo lector no sacó nada útil: se sigue con el principal solo
            }
        }

        ResultadoImportacion resultado;
        try
        {
            resultado = LectorDocumentos.Leer(texto.Texto, texto.DesdeOcr, nombre);
        }
        catch (DocumentoNoReconocidoException) when (segunda is not null)
        {
            // El principal no entendió la foto pero el segundo sí: se usa ese, sin comparación
            Log.Information("Importación: {Archivo} solo lo entendió la segunda lectura", nombre);
            resultado = segunda with { AvisoLectura = "Solo uno de los dos lectores de texto pudo leer esta foto: revisa cada número con el papel con más cuidado." };
            segunda = null;
        }

        // Solo se comparan lecturas del mismo tipo de documento
        if (segunda is not null && segunda.Tipo == resultado.Tipo)
            resultado = SegundaOpinionOcr.Aplicar(resultado, segunda);

        Log.Information("Importación: {Archivo} leído como {Tipo} ({Fichas} cliente(s), OCR={Ocr}, {Aviso})",
            resultado.NombreArchivo, resultado.Tipo, resultado.Fichas.Count, resultado.DesdeOcr, resultado.AvisoLectura);
        return resultado;
    }

    /// <summary>
    /// Préstamos a importar IDÉNTICOS a uno activo que el cliente (por cédula)
    /// ya tiene: mismo capital, tasa, cuotas, frecuencia, método, fecha del
    /// primer pago y cuota de inicio del capital (pedido 2026-09-14). Lo típico
    /// es volver a importar el mismo papel. Un cliente nuevo no tiene duplicados.
    /// </summary>
    public async Task<IReadOnlyList<DuplicadoImportacion>> BuscarDuplicadosAsync(string? cedula,
        IReadOnlyList<NuevoPrestamo> prestamos, CancellationToken ct = default)
    {
        if (await BuscarClienteAsync(cedula, ct) is not { } cliente)
            return [];

        var existentes = (await _prestamos.ObtenerResumenesDelClienteAsync(cliente.Id, ct))
            .Where(e => e.Estado == EstadoPrestamo.Activo)
            .ToList();
        var duplicados = new List<DuplicadoImportacion>();
        for (var i = 0; i < prestamos.Count; i++)
        {
            var p = prestamos[i];
            var igual = existentes.FirstOrDefault(e =>
                e.MontoCapital == p.MontoCapital && e.TasaInteres == p.TasaInteresMensual &&
                e.PlazoCuotas == p.PlazoCuotas && e.Modalidad == p.Modalidad && e.Metodo == p.Metodo &&
                e.FechaInicio == p.FechaPrimerPago &&
                (!p.Metodo.UsaCuotaInicioCapital() || e.CuotaInicioCapital == p.CuotaInicioCapital));
            if (igual is null)
                continue;
            duplicados.Add(new DuplicadoImportacion(i, igual.Id, igual.Codigo,
                await _prestamos.ContarCobrosAsync(igual.Id, ct)));
            existentes.Remove(igual);   // dos importados iguales no apuntan al mismo existente
        }
        return duplicados;
    }

    /// <summary>El cliente que ya existe con esa cédula en esta estancia, si hay.</summary>
    public async Task<Cliente?> BuscarClienteAsync(string? cedula, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cedula))
            return null;
        string normalizada;
        try
        {
            normalizada = ClienteService.NormalizarCedula(cedula);
        }
        catch (ArgumentException)
        {
            return null;
        }
        return await _clientesRepo.ObtenerPorCedulaAsync(normalizada, SesionActual.Modo, ct);
    }

    /// <summary>
    /// Registra un cliente (o usa el que ya existe con esa cédula) y sus
    /// préstamos. Los préstamos llegan sin ClienteId: se lo pone este método.
    /// </summary>
    /// <param name="autorizacion">
    /// La misma regla que Nuevo Préstamo: si quien importa no es administrador,
    /// un administrador tiene que autorizar. Importar no es un atajo.
    /// </param>
    /// <param name="reemplazos">
    /// Préstamos existentes a SOBRESCRIBIR (índice del importado → id del existente),
    /// elegidos por el usuario al avisarle del duplicado. El existente se elimina
    /// (va a Reciclaje, se puede restaurar) DESPUÉS de crear el nuevo, así un fallo
    /// nunca deja al cliente sin ninguno de los dos. Solo sin cobros.
    /// </param>
    public async Task<ResultadoRegistroImportacion> RegistrarAsync(ClienteDatos cliente,
        IReadOnlyList<NuevoPrestamo> prestamos, string nombreArchivo,
        AutorizacionPrestamo? autorizacion = null, CancellationToken ct = default,
        IReadOnlyDictionary<int, long>? reemplazos = null)
    {
        Exigir(Permisos.PrestamosCrear, "importar préstamos");
        if (prestamos.Count == 0)
            throw new ArgumentException("No hay ningún préstamo para registrar.");

        var existente = await BuscarClienteAsync(cliente.Cedula, ct);

        // Todo lo del reemplazo se comprueba ANTES de crear nada
        var aReemplazar = new Dictionary<int, Prestamo>();
        if (reemplazos is { Count: > 0 })
        {
            Exigir(Permisos.PrestamosEliminar, "sobrescribir préstamos (hace falta el permiso de eliminar préstamos)");
            foreach (var (indice, prestamoId) in reemplazos)
            {
                var viejo = await _prestamos.ObtenerPorIdAsync(prestamoId, ct);
                if (indice < 0 || indice >= prestamos.Count || viejo is null || viejo.DeletedAtUtc is not null ||
                    existente is null || viejo.ClienteId != existente.Id)
                    throw new InvalidOperationException(
                        "El préstamo a sobrescribir ya no existe o no es de este cliente. Vuelve a registrar.");
                if (await _prestamos.ContarCobrosAsync(prestamoId, ct) > 0)
                    throw new InvalidOperationException(
                        $"{viejo.Codigo} tiene cobros registrados: no se puede sobrescribir, se perderían sus pagos y recibos.");
                aReemplazar[indice] = viejo;
            }
        }
        long clienteId;
        if (existente is not null)
        {
            clienteId = existente.Id;
        }
        else
        {
            Exigir(Permisos.ClientesEditar, "crear clientes");
            clienteId = await _clientes.CrearAsync(cliente, ct);
        }

        var creados = new List<PrestamoImportado>();
        var reemplazados = new List<string>();
        var marca = $"Importado de \"{nombreArchivo}\" el {FechaNegocio.Hoy:dd/MM/yyyy}.";
        for (var i = 0; i < prestamos.Count; i++)
        {
            var p = prestamos[i];
            try
            {
                var notas = string.IsNullOrWhiteSpace(p.Notas) ? marca : $"{p.Notas}{Environment.NewLine}{marca}";
                if (aReemplazar.TryGetValue(i, out var anterior))
                    notas += $"{Environment.NewLine}Reemplaza a {anterior.Codigo}.";
                var (id, codigo) = await _prestamos.CrearAsync(p with { ClienteId = clienteId, Notas = notas }, autorizacion, ct);
                creados.Add(new PrestamoImportado(id, codigo));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var hecho = (existente is null ? "El cliente ya quedó creado" : "El cliente ya existía") +
                            (creados.Count > 0 ? $" y se registraron {string.Join(", ", creados.Select(c => c.Codigo))}" : string.Empty) +
                            ". Lo que ya entró queda marcado como registrado; corrige el préstamo que falló y vuelve a " +
                            "registrar: el cliente se reconoce por la cédula y no se duplica nada.";
                throw new RegistroImportacionParcialException(
                    $"No se pudo registrar el préstamo {creados.Count + 1} de {prestamos.Count}: {ex.Message} {hecho}",
                    new ResultadoRegistroImportacion(clienteId, existente is null, creados) { Reemplazados = reemplazados }, ex);
            }

            if (aReemplazar.TryGetValue(i, out var viejo))
            {
                try
                {
                    // Sin liberar el NCF: reusar un comprobante lo decide una persona (regla del 2026-09-10)
                    await _prestamos.EliminarAsync(viejo.Id, liberarNcf: false,
                        $"Sobrescrito por {creados[^1].Codigo} al importar \"{nombreArchivo}\".", ct);
                    reemplazados.Add(viejo.Codigo);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new RegistroImportacionParcialException(
                        $"Se registró {creados[^1].Codigo}, pero no se pudo eliminar {viejo.Codigo} ({ex.Message}). " +
                        $"Ahora el cliente tiene los dos: elimina {viejo.Codigo} desde Préstamos.",
                        new ResultadoRegistroImportacion(clienteId, existente is null, creados) { Reemplazados = reemplazados }, ex);
                }
            }
        }

        Log.Information("Importación: {Cliente} ({Nuevo}) con {Cantidad} préstamo(s) desde {Archivo}; sobrescritos: {Reemplazados}",
            clienteId, existente is null ? "nuevo" : "existente", creados.Count, nombreArchivo, reemplazados);
        return new ResultadoRegistroImportacion(clienteId, existente is null, creados) { Reemplazados = reemplazados };
    }

    private static void Exigir(string permiso, string queHacer)
    {
        if (!SesionActual.EsAdmin && !SesionActual.TienePermiso(permiso))
            throw new UnauthorizedAccessException($"No tienes permiso para {queHacer}. Pídeselo al administrador.");
    }
}
