using System.Reflection;
using FAControl.Common;
using FAControl.Models;
using FAControl.Services.Importacion;
using FAControl.ViewModels.Importacion;
using FluentAssertions;

namespace FAControl.Services.Tests;

/// <summary>Botón Cancelar de Importar préstamos (pedido 2026-09-14). Datos inventados.</summary>
public class ImportacionCancelarTests
{
    private sealed class DialogoFalso(bool responde) : IDialogService
    {
        public int Preguntas { get; private set; }
        public bool Confirmar(string titulo, string mensaje) { Preguntas++; return responde; }
        public void Informar(string titulo, string mensaje) { }
        public void MostrarError(string titulo, string mensaje) { }
        public string? PedirTexto(string titulo, string mensaje, string textoInicial = "") => null;
    }

    private const string Tabla = """
        TABLA DE AMORTIZACIÓN
        Monto del préstamo: RD$75,000.00
        Interés: 4% mensual
        Plazo: 8 meses
        """;

    private static ImportarPrestamosViewModel ConDocumento(IDialogService dialogo)
    {
        var vm = new ImportarPrestamosViewModel(null!, null!, dialogo, null!, null!);
        typeof(ImportarPrestamosViewModel).GetMethod("Cargar", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, [LectorDocumentos.Leer(Tabla, true, "equivocada.jpg")]);
        return vm;
    }

    [Fact]
    public void Cancelar_limpia_todo_despues_de_confirmar()
    {
        var dialogo = new DialogoFalso(true);
        var vm = ConDocumento(dialogo);
        vm.PrestamoActual!.CapitalTexto.Should().Be("75,000.00");
        vm.CancelarCommand.CanExecute(null).Should().BeTrue();

        vm.CancelarCommand.Execute(null);

        dialogo.Preguntas.Should().Be(1);
        vm.TieneDocumento.Should().BeFalse();
        vm.Clientes.Should().BeEmpty();
        vm.ClienteActual.Should().BeNull();
        vm.PrestamoActual.Should().BeNull();
        vm.NombreArchivo.Should().BeEmpty();
        vm.DesdeOcr.Should().BeFalse();
        vm.CancelarCommand.CanExecute(null).Should().BeFalse("ya no hay nada que cancelar");
    }

    [Fact]
    public void Si_dice_que_no_no_se_toca_nada()
    {
        var vm = ConDocumento(new DialogoFalso(false));
        vm.CancelarCommand.Execute(null);

        vm.TieneDocumento.Should().BeTrue();
        vm.PrestamoActual!.CapitalTexto.Should().Be("75,000.00");
    }

    [Fact]
    public void Sin_documento_cargado_Cancelar_esta_deshabilitado()
    {
        new ImportarPrestamosViewModel(null!, null!, new DialogoFalso(true), null!, null!)
            .CancelarCommand.CanExecute(null).Should().BeFalse();
    }
}
