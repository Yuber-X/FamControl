using System.Globalization;
using FAControl.Models;

namespace FAControl.Services.Importacion;

/// <summary>
/// Compara lo que leyeron DOS lectores de texto distintos en la misma foto
/// (pedido 2026-09-14: "no se quiere para nada errores con números").
///
/// Dos motores fallan de maneras distintas: Tesseract confunde "$" con "S" y
/// Windows lee "RD$1,000,000.00" como "RD$I". Cuando los dos leen el MISMO
/// número es muy difícil que ambos se hayan equivocado igual; cuando no
/// coinciden, ese campo es justo el que hay que mirar en el papel.
///
/// Nada de esto quita la confirmación: todo número leído de una foto se sigue
/// confirmando (el validador lo exige). Lo que cambia es que el aviso dice
/// si hay motivos para desconfiar más de ese campo.
/// </summary>
public static class SegundaOpinionOcr
{
    private static readonly CultureInfo CulturaRd = CultureInfo.GetCultureInfo("es-DO");

    /// <summary>
    /// Agrega a <paramref name="principal"/> los avisos de la comparación y
    /// llena con la segunda lectura los números que el principal no encontró.
    /// Las fichas se emparejan por posición (el mismo documento da el mismo orden).
    /// </summary>
    public static ResultadoImportacion Aplicar(ResultadoImportacion principal, ResultadoImportacion segunda)
    {
        var coinciden = 0;
        var difieren = 0;

        var fichas = principal.Fichas.Select((ficha, i) =>
        {
            if (i >= segunda.Fichas.Count)
                return ficha;
            var otra = segunda.Fichas[i];

            var avisosCliente = new List<Hallazgo>(ficha.AvisosDelCliente);
            var cliente = ficha.Cliente with
            {
                Cedula = Texto(ficha.Cliente.Cedula, otra.Cliente.Cedula, CamposImportacion.Cedula, avisosCliente),
                Telefono = Texto(ficha.Cliente.Telefono, otra.Cliente.Telefono, CamposImportacion.Telefono, avisosCliente)
            };

            var prestamos = ficha.Prestamos.Select((p, j) =>
            {
                if (j >= otra.Prestamos.Count)
                    return p;
                var q = otra.Prestamos[j];
                var avisos = new List<Hallazgo>(p.AvisosDeLectura);
                return p with
                {
                    Capital = Valor(p.Capital, q.Capital, CamposImportacion.Capital, avisos, v => $"RD$ {v.ToString("N2", CulturaRd)}"),
                    TasaMensual = Valor(p.TasaMensual, q.TasaMensual, CamposImportacion.Tasa, avisos, v => $"{v.ToString("0.####", CulturaRd)}%"),
                    Cuotas = Valor(p.Cuotas, q.Cuotas, CamposImportacion.Cuotas, avisos, v => v.ToString(CulturaRd)),
                    CuotaInicioCapital = Valor(p.CuotaInicioCapital, q.CuotaInicioCapital, CamposImportacion.CuotaInicioCapital, avisos, v => v.ToString(CulturaRd)),
                    FechaPrestamo = Valor(p.FechaPrestamo, q.FechaPrestamo, CamposImportacion.FechaPrestamo, avisos, v => v.ToString("dd/MM/yyyy", CulturaRd)),
                    PrimerPago = Valor(p.PrimerPago, q.PrimerPago, CamposImportacion.PrimerPago, avisos, v => v.ToString("dd/MM/yyyy", CulturaRd)),
                    AvisosDeLectura = avisos
                };
            }).ToList();

            return ficha with { Cliente = cliente, Prestamos = prestamos, AvisosDelCliente = avisosCliente };
        }).ToList();

        var resumen = (coinciden, difieren) switch
        {
            (0, 0) => null,
            (_, 0) => $"La foto se leyó con dos lectores de texto distintos y coincidieron en los {coinciden} números que se compararon. Igual hay que confirmar cada uno con el papel.",
            (0, _) => $"La foto se leyó con dos lectores de texto distintos y NO coincidieron en {difieren} número(s): esos campos dicen qué leyó cada uno. Revísalos con el papel.",
            _ => $"La foto se leyó con dos lectores de texto distintos: coincidieron en {coinciden} número(s) y NO coincidieron en {difieren}. Los que no coinciden dicen qué leyó cada uno; revísalos con el papel."
        };
        return principal with { Fichas = fichas, AvisoLectura = resumen };

        T? Valor<T>(T? a, T? b, string campo, List<Hallazgo> avisos, Func<T, string> formato) where T : struct
        {
            switch (a, b)
            {
                case ({ } x, { } y) when EqualityComparer<T>.Default.Equals(x, y):
                    coinciden++;
                    avisos.Add(new(campo, NivelHallazgo.Advertencia,
                        $"Los dos lectores de texto leyeron lo mismo ({formato(x)}). Es buena señal; igual compáralo con el papel.",
                        false));
                    return a;
                case ({ } x, { } y):
                    difieren++;
                    avisos.Add(new(campo, NivelHallazgo.Advertencia,
                        $"OJO: los dos lectores de texto NO coinciden. Uno leyó {formato(x)} y el otro {formato(y)}. " +
                        $"Se dejó {formato(x)}: míralo en el papel y corrígelo si hace falta.", true));
                    return a;
                case (null, { } y):
                    difieren++;
                    avisos.Add(new(campo, NivelHallazgo.Advertencia,
                        $"Este dato solo lo encontró uno de los dos lectores de texto ({formato(y)}). Compáralo con el papel.", true));
                    return b;
                case ({ }, null):
                    difieren++;
                    avisos.Add(new(campo, NivelHallazgo.Advertencia,
                        "Este dato solo lo encontró uno de los dos lectores de texto. Compáralo con el papel.", true));
                    return a;
                default:
                    return null;
            }
        }

        string? Texto(string? a, string? b, string campo, List<Hallazgo> avisos)
        {
            var da = Digitos(a);
            var db = Digitos(b);
            if (da.Length == 0 && db.Length == 0)
                return a;
            if (da == db)
            {
                coinciden++;
                avisos.Add(new(campo, NivelHallazgo.Advertencia,
                    $"Los dos lectores de texto leyeron lo mismo ({a}). Es buena señal; igual compáralo con el papel.", false));
                return a;
            }
            difieren++;
            if (da.Length == 0)
            {
                avisos.Add(new(campo, NivelHallazgo.Advertencia,
                    $"Este dato solo lo encontró uno de los dos lectores de texto ({b}). Compáralo con el papel.", true));
                return b;
            }
            avisos.Add(new(campo, NivelHallazgo.Advertencia,
                db.Length == 0
                    ? "Este dato solo lo encontró uno de los dos lectores de texto. Compáralo con el papel."
                    : $"OJO: los dos lectores de texto NO coinciden. Uno leyó {a} y el otro {b}. Se dejó {a}: míralo en el papel.",
                true));
            return a;
        }
    }

    private static string Digitos(string? texto) =>
        texto is null ? string.Empty : new string(texto.Where(char.IsDigit).ToArray());
}
