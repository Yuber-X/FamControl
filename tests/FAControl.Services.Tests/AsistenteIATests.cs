using System.Text.Json;
using FluentAssertions;
using FAControl.Common;
using FAControl.Services.IA;

namespace FAControl.Services.Tests;

/// <summary>
/// Capa "Aumentar inteligencia" de FAControl: catálogo de modelos, prompt de
/// sistema (consciente del modo) y filtrado de herramientas por modo. Las partes
/// de red (API) no se prueban aquí — requieren una key real, que coloca Yuber.
/// </summary>
public class AsistenteIATests
{
    [Fact]
    public void ModeloPorDefecto_EsSonnet()
    {
        CatalogoModelos.IdPorDefecto.Should().Be("claude-sonnet-5-5");
        CatalogoModelos.Resolver(null).Id.Should().Be("claude-sonnet-5-5");
        CatalogoModelos.Resolver("").Id.Should().Be("claude-sonnet-5-5");
    }

    [Fact]
    public void Resolver_ModeloDesconocido_CaeEnElPorDefecto()
    {
        CatalogoModelos.Resolver("modelo-que-no-existe").Id.Should().Be("claude-sonnet-5-5");
    }

    [Fact]
    public void Resolver_DevuelveElModeloPedidoSiExiste()
    {
        CatalogoModelos.Resolver("claude-opus-5-5").Nombre.Should().Be("Opus 5.5");
        CatalogoModelos.Resolver("claude-haiku-5-5").Nombre.Should().Be("Haiku 5.5");
    }

    [Fact]
    public void Catalogo_TieneLosTresModelosConDescripcion()
    {
        CatalogoModelos.Todos.Should().HaveCount(3);
        CatalogoModelos.Todos.Should().OnlyContain(m =>
            !string.IsNullOrWhiteSpace(m.Nombre) && !string.IsNullOrWhiteSpace(m.Descripcion));
    }

    [Fact]
    public void PromptSistema_IncluyeNegocioYReglasDeSeguridad()
    {
        var prompt = PromptSistema.Construir("Familia Almonte", ModoApp.PrestControl);

        prompt.Should().Contain("Familia Almonte");
        prompt.Should().Contain("ACCESO_DENEGADO");   // respeta negación por permisos
        prompt.Should().Contain("NUNCA inventes");    // no alucinar cifras
        prompt.Should().Contain("confirma");          // no ejecuta operaciones solo
    }

    [Fact]
    public void PromptSistema_IncluyeObservacionDeMetadatos()
    {
        var prompt = PromptSistema.Construir("Familia Almonte", ModoApp.PrestControl);

        prompt.Should().Contain("OBSERVACIÓN");   // sección de metadatos para mejoras
        prompt.Should().Contain("bug");           // observar fallos
        prompt.Should().Contain("NUNCA pongas datos personales");
    }

    [Fact]
    public void PromptSistema_SeAdaptaAlModo()
    {
        var prestamos = PromptSistema.Construir("Familia Almonte", ModoApp.PrestControl);
        var pos = PromptSistema.Construir("Familia Almonte", ModoApp.Pos500);

        prestamos.Should().Contain("PRÉSTAMOS");
        pos.Should().Contain("PUNTO DE VENTA");
        prestamos.Should().NotBe(pos);
    }

    [Fact]
    public void Herramienta_AplicaAlModo_CuandoLoIncluyeOEstaVacio()
    {
        Func<JsonElement, CancellationToken, Task<string>> nada = (_, _) => Task.FromResult("");

        var soloCredito = new HerramientaAsistente(
            "x", "y", new { }, [ModoApp.PrestControl, ModoApp.AutoControl], nada);
        var paraTodos = new HerramientaAsistente(
            "x", "y", new { }, [], nada);

        soloCredito.AplicaA(ModoApp.PrestControl).Should().BeTrue();
        soloCredito.AplicaA(ModoApp.Pos500).Should().BeFalse();
        paraTodos.AplicaA(ModoApp.Pos500).Should().BeTrue();   // vacío = todos
    }
}
