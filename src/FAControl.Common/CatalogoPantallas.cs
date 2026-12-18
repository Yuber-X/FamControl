namespace FAControl.Common;

/// <summary>Una pantalla reportable y sus secciones conocidas.</summary>
public sealed record PantallaReporte(string Nombre, IReadOnlyList<string> Secciones);

/// <summary>
/// Catálogo curado de pantallas y secciones para el reporte al técnico. El
/// cliente elige la pantalla y la sección exacta del problema desde dos listas
/// en cascada, en vez de escribirlas a mano. Cubre los módulos de la suite
/// (préstamos, dealer, autos, POS); si algo no encaja, queda "General".
/// </summary>
public static class CatalogoPantallas
{
    public const string SeccionGeneral = "General / No estoy seguro";

    public static readonly IReadOnlyList<PantallaReporte> Pantallas =
    [
        new("Panel de control", [SeccionGeneral, "Indicadores / resumen", "Alertas", "Accesos rápidos"]),
        new("Clientes", [SeccionGeneral, "Lista de clientes", "Ficha del cliente", "Nuevo / editar cliente", "Buró / historial"]),
        new("Préstamos", [SeccionGeneral, "Lista de préstamos", "Nuevo préstamo", "Detalle / cuotas", "Importar préstamos", "Cálculo de interés"]),
        new("Cobros / Pagos", [SeccionGeneral, "Registrar cobro", "Anular cobro", "Métodos de pago", "Comprobante / NCF", "Reprogramación de cuotas"]),
        new("Vehículos", [SeccionGeneral, "Lista de vehículos", "Ficha del vehículo", "Nuevo / editar", "Reparaciones"]),
        new("Ventas (financiadas / contado)", [SeccionGeneral, "Lista de ventas", "Nueva venta", "Financiamiento", "Ventas a plazo"]),
        new("Alquileres", [SeccionGeneral, "Lista de alquileres", "Nuevo alquiler", "Detalle", "Renovación"]),
        new("Punto de venta (POS)", [SeccionGeneral, "Facturar / vender", "Cobro", "Cuadre de caja", "Impresión del ticket"]),
        new("Productos / Inventario", [SeccionGeneral, "Lista de productos", "Nuevo / editar producto", "Precios", "Existencia / stock"]),
        new("Reportes", [SeccionGeneral, "Filtros / fechas", "Exportar", "Totales / cuadres"]),
        new("Usuarios y permisos", [SeccionGeneral, "Lista de usuarios", "Crear / editar usuario", "Roles y permisos", "Contraseñas"]),
        new("Configuración", [SeccionGeneral, "Datos del negocio", "Correo (Gmail)", "Inteligencia (Chispa)", "Respaldo / exportación", "Reportar al Técnico"]),
        new("Asistente (Chispa)", [SeccionGeneral, "Chat / respuestas", "Guías paso a paso", "Inteligencia (Claude)", "El personaje / animaciones"]),
        new("Inicio de sesión", [SeccionGeneral, "Usuario / contraseña", "Bloqueo por intentos", "Primer arranque / wizard"]),
        new("Otra pantalla", [SeccionGeneral]),
    ];

    public static IReadOnlyList<string> NombresPantallas =>
        Pantallas.Select(p => p.Nombre).ToList();

    public static IReadOnlyList<string> SeccionesDe(string? pantalla)
    {
        var p = Pantallas.FirstOrDefault(x => x.Nombre == pantalla);
        return p?.Secciones ?? [SeccionGeneral];
    }
}
