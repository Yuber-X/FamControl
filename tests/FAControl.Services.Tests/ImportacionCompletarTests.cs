using FAControl.Models;
using FAControl.ViewModels;
using FAControl.ViewModels.Importacion;
using FluentAssertions;

namespace FAControl.Services.Tests;

/// <summary>
/// Completar una ficha importada con un SEGUNDO archivo (pedido 2026-09-14):
/// el cliente en un documento y el préstamo en otro. Lo ya escrito no se pisa
/// salvo que se pida, y lo que llega no entra confirmado.
/// </summary>
public class ImportacionCompletarTests
{
    private static readonly IReadOnlyList<Opcion<MetodoAmortizacion>> Metodos =
        [.. Enum.GetValues<MetodoAmortizacion>().Select(m => new Opcion<MetodoAmortizacion>(m, m.ToString()))];
    private static readonly IReadOnlyList<Opcion<Modalidad>> Modalidades =
        [.. Enum.GetValues<Modalidad>().Select(m => new Opcion<Modalidad>(m, m.ToString()))];

    private static PrestamoImportacionVm Prestamo(PrestamoLeido leido, bool ocr = false) =>
        new(leido, ocr, () => { }, Metodos, Modalidades);

    private static readonly PrestamoLeido TablaDeUnaFoto = new()
    {
        Capital = 1_000_000m, TasaMensual = 5m, Cuotas = 13,
        Metodo = MetodoAmortizacion.CapitalDiferidoAbierto, Modalidad = Modalidad.Mensual,
        CuotaInicioCapital = 7
    };

    [Fact]
    public void Un_prestamo_vacio_se_llena_con_la_tabla_de_otro_archivo()
    {
        var p = Prestamo(new PrestamoLeido { Modalidad = Modalidad.Mensual });
        p.SinDatosEnElDocumento.Should().BeTrue();

        p.Completar(TablaDeUnaFoto, desdeOcr: true, reemplazar: false);

        p.CapitalTexto.Should().Be("1,000,000.00");
        p.CuotasTexto.Should().Be("13");
        p.SinDatosEnElDocumento.Should().BeFalse();
        // Vino de una foto: el capital pide confirmación aunque el préstamo empezó escrito a mano
        p.EstadoCapital.Advertencia.Should().BeTrue();
        p.Listo.Should().BeFalse();
    }

    [Fact]
    public void Sin_reemplazar_lo_que_el_usuario_escribio_no_se_toca()
    {
        var p = Prestamo(new PrestamoLeido { Modalidad = Modalidad.Mensual });
        p.CapitalTexto = "900,000.00";           // lo escribió el usuario: confirmado

        p.Completar(TablaDeUnaFoto, desdeOcr: true, reemplazar: false);

        p.CapitalTexto.Should().Be("900,000.00");
        p.EstadoCapital.Advertencia.Should().BeFalse();
        p.TasaTexto.Should().Be("5");           // lo vacío sí se llenó
        p.EstadoTasa.Advertencia.Should().BeTrue();
    }

    [Fact]
    public void Reemplazando_lo_nuevo_pisa_y_hay_que_volver_a_confirmarlo()
    {
        var p = Prestamo(new PrestamoLeido { Modalidad = Modalidad.Mensual });
        p.CapitalTexto = "900,000.00";

        p.Completar(TablaDeUnaFoto, desdeOcr: true, reemplazar: true);

        p.CapitalTexto.Should().Be("1,000,000.00");
        p.EstadoCapital.Advertencia.Should().BeTrue();
        p.Confirmados.Should().NotContain(CamposImportacion.Capital);
    }

    [Fact]
    public void Un_archivo_sin_prestamo_no_borra_nada()
    {
        var p = Prestamo(TablaDeUnaFoto with { PrimerPago = new DateOnly(2026, 10, 14) });
        p.Completar(new PrestamoLeido(), desdeOcr: false, reemplazar: true);

        p.CapitalTexto.Should().Be("1,000,000.00");
        p.PrimerPago.Should().Be(new DateTime(2026, 10, 14));
    }

    [Fact]
    public void Lo_que_llega_de_un_pdf_no_hereda_el_aviso_de_foto_del_primer_archivo()
    {
        var p = Prestamo(new PrestamoLeido { Capital = 50_000m, Modalidad = Modalidad.Mensual }, ocr: true);
        p.EstadoCapital.Advertencia.Should().BeTrue();

        p.Completar(new PrestamoLeido { TasaMensual = 4m }, desdeOcr: false, reemplazar: false);

        p.EstadoCapital.Advertencia.Should().BeTrue();   // sigue siendo de la foto
        p.EstadoTasa.Advertencia.Should().BeFalse();     // del PDF: exacto
    }

    [Fact]
    public void El_cliente_se_completa_con_los_datos_de_otro_archivo_sin_pisar_lo_escrito()
    {
        var c = new ClienteImportacionVm(
            new FichaImportada(new ClienteLeido(), [new PrestamoLeido()], []), false, () => { });
        c.SinDatosEnElDocumento.Should().BeTrue();
        c.Nombre = "Carmen";

        c.Completar(new FichaImportada(new ClienteLeido
        {
            Nombre = "Carmen Rosa", Apellido = "Perez", Cedula = "001-0000000-9", Direccion = "Calle Duarte 12"
        }, [], []), desdeOcr: true, reemplazar: false);

        c.Nombre.Should().Be("Carmen");
        c.Apellido.Should().Be("Perez");
        c.Cedula.Should().Be("001-0000000-9");
        c.SinDatosEnElDocumento.Should().BeFalse();
        c.EstadoCedula.Advertencia.Should().BeTrue();    // cédula de una foto: se confirma
        c.EstadoApellido.Advertencia.Should().BeFalse();
    }
}
