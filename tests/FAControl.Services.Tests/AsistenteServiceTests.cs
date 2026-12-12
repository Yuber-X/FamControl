using FluentAssertions;
using FAControl.Common;
using FAControl.Services.Asistente;

namespace FAControl.Services.Tests;

public class AsistenteServiceTests
{
    // -------------------------------------------------------------------
    // Guión de prueba: pequeño y controlado, para no depender del contenido
    // real. La carga del guión embebido se prueba aparte, más abajo.
    // -------------------------------------------------------------------
    private static GuionAsistente GuionDePrueba() => new()
    {
        Temas =
        [
            new TemaAsistente
            {
                Id = "eliminar-prestamo",
                Titulo = "Eliminar un préstamo",
                Modos = ["PrestControl", "AutoControl"],
                Claves = ["eliminar", "borrar", "quitar", "prestamo"],
                Respuesta = "Te llevo paso a paso.",
                Destacado = true,
                Pasos = [new PasoGuia(1, "Entra a Préstamos")]
            },
            new TemaAsistente
            {
                Id = "nuevo-prestamo",
                Titulo = "Hacer un préstamo nuevo",
                Modos = ["PrestControl"],
                Claves = ["nuevo", "crear", "prestamo", "prestar"],
                Respuesta = "Entra a Nuevo préstamo.",
                Destacado = true
            },
            new TemaAsistente
            {
                Id = "respaldo",
                Titulo = "Hacer un respaldo",
                Modos = [], // transversal: aplica a todos los modos
                Claves = ["respaldo", "backup", "copia", "seguridad"],
                Respuesta = "Entra a Configuración.",
                Destacado = true
            }
        ]
    };

    private static AsistenteService Sut() => new(GuionDePrueba());

    // ===================================================================
    // Normalización y tokenización (el corazón de "sin tildes, sin signos")
    // ===================================================================

    [Theory]
    [InlineData("Préstamo", "prestamo")]
    [InlineData("CÓMO", "como")]
    [InlineData("  ¿Eliminar?  ", "eliminar")]
    [InlineData("niño", "nino")]
    public void Normalizar_quita_acentos_mayusculas_y_signos(string entrada, string esperado)
    {
        CoincididorTemas.Normalizar(entrada).Should().Be(esperado);
    }

    [Fact]
    public void Tokenizar_descarta_palabras_vacias_y_cortas()
    {
        var tokens = CoincididorTemas.Tokenizar("¿cómo elimino un préstamo?");
        tokens.Should().Contain("elimino").And.Contain("prestamo");
        tokens.Should().NotContain("como").And.NotContain("un");
    }

    // ===================================================================
    // Búsqueda: el caso estrella
    // ===================================================================

    [Fact]
    public void Buscar_como_elimino_un_prestamo_sin_tildes_encuentra_el_tema_correcto()
    {
        var resultados = Sut().Buscar("como elimino un prestamo", ModoApp.PrestControl);

        resultados.Should().NotBeEmpty();
        resultados[0].Id.Should().Be("eliminar-prestamo");
    }

    [Fact]
    public void Buscar_sin_coincidencias_devuelve_vacio()
    {
        Sut().Buscar("el clima de mañana", ModoApp.PrestControl).Should().BeEmpty();
    }

    [Fact]
    public void Buscar_consulta_vacia_devuelve_vacio()
    {
        Sut().Buscar("   ", ModoApp.PrestControl).Should().BeEmpty();
    }

    // ===================================================================
    // Filtro por modo
    // ===================================================================

    [Fact]
    public void Buscar_no_devuelve_temas_de_otro_modo()
    {
        // "nuevo-prestamo" es solo de PrestControl: no debe salir en el POS.
        var resultados = Sut().Buscar("prestamo nuevo", ModoApp.Pos500);
        resultados.Should().NotContain(t => t.Id == "nuevo-prestamo");
    }

    [Fact]
    public void Buscar_tema_transversal_aparece_en_cualquier_modo()
    {
        // "respaldo" tiene Modos vacío: aplica a todos.
        Sut().Buscar("respaldo", ModoApp.Pos500).Should().Contain(t => t.Id == "respaldo");
        Sut().Buscar("respaldo", ModoApp.DealerControl).Should().Contain(t => t.Id == "respaldo");
    }

    // ===================================================================
    // Sugerencias y acceso por id
    // ===================================================================

    [Fact]
    public void Sugerencias_del_POS_no_traen_temas_exclusivos_de_prestamos()
    {
        var sugerencias = Sut().Sugerencias(ModoApp.Pos500);
        sugerencias.Should().OnlyContain(t => CoincididorTemas.AplicaAlModo(t, "Pos500"));
        sugerencias.Should().Contain(t => t.Id == "respaldo");
    }

    [Fact]
    public void ObtenerTema_devuelve_el_tema_o_null()
    {
        Sut().ObtenerTema("eliminar-prestamo").Should().NotBeNull();
        Sut().ObtenerTema("no-existe").Should().BeNull();
    }

    // ===================================================================
    // Integración: el guión REAL embebido carga y trae el tema estrella
    // ===================================================================

    [Fact]
    public void Guion_embebido_carga_y_contiene_eliminar_prestamo()
    {
        var real = new AsistenteService(); // lee guion-es-do.json embebido
        real.Temas.Should().NotBeEmpty("el guión embebido debe cargar");
        real.ObtenerTema("eliminar-prestamo").Should().NotBeNull();
    }

    [Fact]
    public void Guion_embebido_separa_el_contenido_por_modo()
    {
        var real = new AsistenteService();

        // El POS tiene sus propios temas...
        real.ObtenerTema("pos-vender").Should().NotBeNull();
        real.Buscar("vender factura", ModoApp.Pos500)
            .Should().Contain(t => t.Id == "pos-vender");

        // ...y no debe ofrecer el flujo de préstamos en el POS.
        real.Buscar("eliminar prestamo", ModoApp.Pos500)
            .Should().NotContain(t => t.Id == "eliminar-prestamo");

        // DealControl tiene lo suyo.
        real.Buscar("agregar vehiculo al inventario", ModoApp.DealerControl)
            .Should().Contain(t => t.Id == "deal-nuevo-vehiculo");
    }
}
