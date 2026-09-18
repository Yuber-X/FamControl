using FAControl.Common;
using FAControl.Models;
using FAControl.ViewModels;
using FluentAssertions;

namespace FAControl.Services.Tests;

/// <summary>
/// Nuevo préstamo con el método abierto (cliente, 2026-09-18): "Cantidad de
/// cuotas" no se ve ni se puede usar hasta que se elija otro método.
/// </summary>
public class PrestamoAbiertoPantallaTests
{
    private static PrestamoNuevoViewModel Pantalla() =>
        new(null!, null!, new AmortizacionService(), null!, null!, new AjustesLocales(), null!, null!, null!);

    private static void Elegir(PrestamoNuevoViewModel vm, MetodoAmortizacion metodo) =>
        vm.MetodoSeleccionado = vm.Metodos.Single(m => m.Valor == metodo);

    [Fact]
    public void Con_el_prestamo_abierto_la_cantidad_de_cuotas_desaparece()
    {
        var vm = Pantalla();
        vm.MuestraCantidadCuotas.Should().BeTrue("con el método de siempre se pide");

        Elegir(vm, MetodoAmortizacion.FrancesAbierto);

        vm.MuestraCantidadCuotas.Should().BeFalse();
        vm.EsAbiertoSinCuotas.Should().BeTrue("en su lugar aparece el recuadro de 36/48 meses");
        vm.PlazoTexto.Should().Be(AmortizacionService.PlazoAbiertoPorDefecto.ToString());
    }

    [Fact]
    public void Al_cambiar_de_metodo_vuelve_a_aparecer()
    {
        var vm = Pantalla();
        Elegir(vm, MetodoAmortizacion.FrancesAbierto);

        Elegir(vm, MetodoAmortizacion.Frances);

        vm.MuestraCantidadCuotas.Should().BeTrue();
        vm.EsAbiertoSinCuotas.Should().BeFalse();
    }

    [Fact]
    public void Avisa_a_la_pantalla_cuando_cambia()
    {
        var vm = Pantalla();
        var avisos = new List<string?>();
        vm.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);

        Elegir(vm, MetodoAmortizacion.FrancesAbierto);

        avisos.Should().Contain(nameof(PrestamoNuevoViewModel.MuestraCantidadCuotas),
            "sin el aviso el campo seguiría a la vista");
    }

    [Fact]
    public void Los_meses_del_abierto_pasan_al_plazo()
    {
        var vm = Pantalla();
        Elegir(vm, MetodoAmortizacion.FrancesAbierto);

        vm.MesesAbiertoSeleccionado = 48;

        vm.PlazoTexto.Should().Be("48");
    }
}
