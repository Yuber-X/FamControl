using FluentAssertions;
using FAControl.Common;
using FAControl.Services;
using Xunit;

namespace FAControl.Services.Tests;

/// <summary>
/// Pruebas del "Reportar al Técnico" que NO tocan la base de datos: el catálogo
/// de pantallas (listas en cascada) y los metadatos del software que se adjuntan.
/// </summary>
public class ReporteTecnicoTests
{
    [Fact]
    public void Catalogo_tiene_pantallas_y_todas_incluyen_General()
    {
        CatalogoPantallas.NombresPantallas.Should().NotBeEmpty();
        CatalogoPantallas.Pantallas.Should()
            .OnlyContain(p => p.Secciones.Contains(CatalogoPantallas.SeccionGeneral),
                "cada pantalla debe ofrecer la opción 'General' por si el cliente no sabe la sección");
    }

    [Fact]
    public void SeccionesDe_pantalla_conocida_devuelve_sus_secciones()
    {
        var primera = CatalogoPantallas.NombresPantallas[0];
        CatalogoPantallas.SeccionesDe(primera).Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("pantalla-que-no-existe")]
    [InlineData(null)]
    public void SeccionesDe_desconocida_cae_a_General(string? pantalla)
    {
        CatalogoPantallas.SeccionesDe(pantalla).Should()
            .ContainSingle().Which.Should().Be(CatalogoPantallas.SeccionGeneral);
    }

    [Fact]
    public void Metadatos_incluyen_producto_version_y_mapa_de_pantallas()
    {
        var ajustes = new AjustesLocales { NombreNegocio = "Negocio de Prueba" };
        var md = new MetadatosSoftwareService(ajustes).ConstruirMarkdown();

        md.Should().Contain("FAControl");
        md.Should().Contain("Negocio de Prueba");
        md.Should().Contain("Mapa de pantallas");
        md.Should().Contain(CatalogoPantallas.NombresPantallas[0]);
    }

    [Fact]
    public void Metadatos_reflejan_que_la_inteligencia_no_esta_activa_por_defecto()
    {
        var md = new MetadatosSoftwareService(new AjustesLocales()).ConstruirMarkdown();
        md.Should().Contain("no activa");
    }
}
