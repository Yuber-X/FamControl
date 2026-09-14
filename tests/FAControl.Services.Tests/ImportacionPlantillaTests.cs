using ClosedXML.Excel;
using FluentAssertions;
using FAControl.Models;
using FAControl.Services.Importacion;

namespace FAControl.Services.Tests;

/// <summary>
/// La plantilla de Excel de ida y vuelta: FAControl la crea, el cliente la llena
/// (como la llenaría una persona: con un segundo préstamo en la fila de abajo y
/// algún monto escrito como texto) y FAControl la lee.
/// </summary>
public sealed class ImportacionPlantillaTests : IDisposable
{
    private readonly string _ruta = Path.Combine(Path.GetTempPath(), $"plantilla-{Guid.NewGuid():N}.xlsx");

    public void Dispose()
    {
        if (File.Exists(_ruta))
            File.Delete(_ruta);
    }

    private static int Col(IXLWorksheet hoja, string titulo) =>
        hoja.Row(1).CellsUsed().First(c => c.GetString().StartsWith(titulo, StringComparison.Ordinal)).Address.ColumnNumber;

    [Fact]
    public void Se_crea_la_plantilla_y_se_lee_exacta()
    {
        PlantillaImportacion.Crear(_ruta);
        PlantillaImportacion.EsPlantilla(_ruta).Should().BeTrue();

        using (var libro = new XLWorkbook(_ruta))
        {
            var h = libro.Worksheet(PlantillaImportacion.HojaDatos);
            void Poner(int fila, string titulo, object valor)
            {
                var c = h.Cell(fila, Col(h, titulo));
                switch (valor)
                {
                    case string s: c.Value = s; break;
                    case int i: c.Value = i; break;
                    case double d: c.Value = d; break;
                    case DateTime t: c.Value = t; break;
                }
            }

            // Cliente 1, préstamo 1
            Poner(2, "Nombre", "José Luis"); Poner(2, "Apellido", "Luciano");
            Poner(2, "Cédula", "00100000009"); Poner(2, "Teléfono", "8095550101");
            Poner(2, "Capital", 150000); Poner(2, "Tasa", 3); Poner(2, "Cuotas", 18);
            Poner(2, "Método", "Interés fijo (dominicano)"); Poner(2, "Frecuencia", "Mensual");
            Poner(2, "Fecha del préstamo", new DateTime(2026, 6, 2)); Poner(2, "Primer pago", new DateTime(2026, 7, 2));
            Poner(2, "Garantía", "Automóvil Suzuki");

            // Cliente 1, préstamo 2: la fila del cliente vacía, el capital escrito como texto
            Poner(3, "Capital", "RD$400,000"); Poner(3, "Tasa", 2.5); Poner(3, "Cuotas", 12);
            Poner(3, "Método", "Abierto (solo interés)"); Poner(3, "Frecuencia", "Mensual");
            Poner(3, "Primer pago", new DateTime(2026, 8, 1));

            // Cliente 2: sin cédula y con un método que no está en la lista
            Poner(4, "Nombre", "Ana"); Poner(4, "Apellido", "Prueba");
            Poner(4, "Capital", 20000); Poner(4, "Tasa", 6); Poner(4, "Cuotas", 5);
            Poner(4, "Método", "a redicto"); Poner(4, "Frecuencia", "Mensual");
            Poner(4, "Primer pago", new DateTime(2026, 8, 3));

            // Cliente 1 otra vez, repitiendo la cédula con guiones: tercer préstamo suyo
            Poner(5, "Nombre", "José Luis"); Poner(5, "Apellido", "Luciano"); Poner(5, "Cédula", "001-0000000-9");
            Poner(5, "Capital", 50000.5); Poner(5, "Tasa", 3); Poner(5, "Cuotas", 6);
            Poner(5, "Método", "Sistema francés"); Poner(5, "Frecuencia", "Quincenal");
            Poner(5, "Primer pago", new DateTime(2026, 9, 15));
            libro.Save();
        }

        var r = PlantillaImportacion.Leer(_ruta);
        r.Tipo.Should().Be(TipoDocumentoImportado.PlantillaExcel);
        r.DesdeOcr.Should().BeFalse();
        r.Fichas.Should().HaveCount(2, "tres préstamos de José Luis y uno de Ana");

        var jose = r.Fichas[0];
        jose.Cliente.Cedula.Should().Be("001-0000000-9");
        jose.Cliente.Telefono.Should().Be("809-555-0101");
        jose.Prestamos.Should().HaveCount(3);

        var p1 = jose.Prestamos[0];
        p1.Capital.Should().Be(150_000m);
        p1.TasaMensual.Should().Be(3m);
        p1.Cuotas.Should().Be(18);
        p1.Metodo.Should().Be(MetodoAmortizacion.CuotaFija);
        p1.FechaPrestamo.Should().Be(new DateOnly(2026, 6, 2));
        p1.PrimerPago.Should().Be(new DateOnly(2026, 7, 2));
        ValidadorImportacion.ValidarPrestamo(p1, false, new HashSet<string>()).Should().BeEmpty(
            "lo que viene de la plantilla con números en celdas de número no tiene nada que dudar");

        jose.Prestamos[1].Capital.Should().Be(400_000m, "\"RD$400,000\" escrito como texto se interpreta igual");
        jose.Prestamos[1].TasaMensual.Should().Be(2.5m);
        jose.Prestamos[1].Metodo.Should().Be(MetodoAmortizacion.SoloInteres);

        jose.Prestamos[2].Capital.Should().Be(50_000.50m);
        jose.Prestamos[2].Modalidad.Should().Be(Modalidad.Quincenal);

        var ana = r.Fichas[1];
        ana.Cliente.Cedula.Should().BeNull();
        ana.Prestamos[0].Metodo.Should().BeNull();
        ValidadorImportacion.ValidarPrestamo(ana.Prestamos[0], false, new HashSet<string>())
            .Should().Contain(h => h.Campo == CamposImportacion.Metodo && h.Mensaje.Contains("a redicto"));
    }

    [Fact]
    public void Una_plantilla_vacia_lo_explica()
    {
        PlantillaImportacion.Crear(_ruta);
        var accion = () => PlantillaImportacion.Leer(_ruta);
        accion.Should().Throw<DocumentoNoReconocidoException>().WithMessage("*vacía*");
    }

    [Fact]
    public void Un_excel_cualquiera_no_es_la_plantilla()
    {
        using (var libro = new XLWorkbook())
        {
            libro.AddWorksheet("Hoja1").Cell(1, 1).Value = "Cliente";
            libro.SaveAs(_ruta);
        }
        PlantillaImportacion.EsPlantilla(_ruta).Should().BeFalse();
    }
}
