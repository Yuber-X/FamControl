using FluentAssertions;
using FAControl.Models;
using FAControl.Services;

namespace FAControl.Services.Tests;

/// <summary>
/// El contador de la papelera (046).
///
/// Es la única promesa que la pantalla le hace al usuario — "te quedan N días
/// para arrepentirte" — y la purga borra basándose en la misma fecha. Si esta
/// cuenta miente, alguien pierde una cartera un día antes de lo que creía.
/// </summary>
public class ReciclajeDiasTests
{
    private static readonly DateTime Ahora = new(2026, 9, 10, 15, 0, 0, DateTimeKind.Utc);

    private static ItemReciclaje Eliminado(DateTime cuando) => new(
        TipoReciclaje.Prestamo, 1, "P-0007", "María Nuñez",
        25_000m, "prueba del empleado", "yub", cuando);

    private static int Restantes(DateTime eliminadoEn) =>
        Eliminado(eliminadoEn).DiasRestantes(ReciclajeService.DiasEnPapelera, Ahora);

    [Fact]
    public void Recien_eliminado_tiene_los_quince_dias_completos()
    {
        Restantes(Ahora).Should().Be(ReciclajeService.DiasEnPapelera);
    }

    [Theory]
    [InlineData(1, 14)]
    [InlineData(7, 8)]
    [InlineData(14, 1)]
    public void Va_bajando_un_dia_por_dia(int diasTranscurridos, int esperado)
    {
        Restantes(Ahora.AddDays(-diasTranscurridos)).Should().Be(esperado);
    }

    [Fact]
    public void El_dia_del_vencimiento_marca_cero()
    {
        // Eliminado hace exactamente 15 días: ya le toca.
        Restantes(Ahora.AddDays(-ReciclajeService.DiasEnPapelera)).Should().Be(0);
    }

    [Fact]
    public void Nunca_devuelve_negativos()
    {
        // Si la app pasó un mes cerrada, la fila vencida muestra 0, no -17.
        // Un negativo en pantalla no significa nada para quien lo lee.
        Restantes(Ahora.AddDays(-32)).Should().Be(0);
    }

    [Fact]
    public void Unas_horas_de_vida_cuentan_como_un_dia()
    {
        // Eliminado hace 14 días y 20 horas: le quedan horas, no cero.
        // Se redondea HACIA ARRIBA a propósito: mientras la purga no lo haya
        // tocado, el registro todavía se puede restaurar, y decir "0" invitaría
        // a darlo por perdido.
        Restantes(Ahora.AddDays(-14).AddHours(-20)).Should().Be(1);
    }

    [Fact]
    public void Un_cliente_sin_monto_ni_motivo_sigue_contando_igual()
    {
        // Las otras dos gavetas traen medio item vacío (la tabla cliente no
        // guarda quién ni por qué borró). El contador no depende de eso.
        var cliente = new ItemReciclaje(
            TipoReciclaje.Cliente, 5, "001-1234567-8", "Pedro Almonte",
            null, null, null, Ahora.AddDays(-10));

        cliente.DiasRestantes(ReciclajeService.DiasEnPapelera, Ahora).Should().Be(5);
    }
}
