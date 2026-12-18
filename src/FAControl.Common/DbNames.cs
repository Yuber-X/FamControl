namespace FAControl.Common;

/// <summary>
/// Nombres de tablas de la base de datos. Prohibido usar cadenas mágicas
/// para tablas en los repositorios — siempre referenciar estas constantes.
/// </summary>
public static class DbNames
{
    public const string Usuario = "usuario";
    public const string Sesion = "sesion";
    // Multicuentas (005_multicuentas.sql)
    public const string Rol = "rol";
    public const string Permiso = "permiso";
    public const string RolPermiso = "rol_permiso";
    /// <summary>A que catalogo de permisos pertenece cada permiso (047).</summary>
    public const string PermisoModo = "permiso_modo";
    public const string UsuarioPermiso = "usuario_permiso";
    public const string UsuarioModoRol = "usuario_modo_rol";   // roles por modo (011)
    public const string UsuarioModoPermiso = "usuario_modo_permiso";   // permisos por pantalla (013)
    public const string Cliente = "cliente";
    public const string Prestamo = "prestamo";
    public const string Cuota = "cuota";
    public const string Pago = "pago";
    /// <summary>Agrupa los pago de un mismo cobro y guarda el snapshot para anular (052).</summary>
    public const string Cobro = "cobro";
    public const string Auditoria = "auditoria";
    public const string Contador = "contador";
    // DealerControl / AutoControl (Tier 5)
    public const string Vehiculo = "vehiculo";
    public const string VentaVehiculo = "venta_vehiculo";
    public const string Alquiler = "alquiler";
    /// <summary>Cobros de un alquiler (034): talonario propio RA-000001.</summary>
    public const string AlquilerPago = "alquiler_pago";
    /// <summary>Renovaciones de un alquiler (039): cada tramo con su tarifa.</summary>
    public const string AlquilerRenovacion = "alquiler_renovacion";
    public const string VehiculoGasto = "vehiculo_gasto";
    // Comprobante fiscal (012)
    public const string NcfSecuencia = "ncf_secuencia";
    /// <summary>Comprobantes devueltos a la bolsa al eliminar un prestamo (046).</summary>
    public const string NcfLiberado = "ncf_liberado";
    // Ficha del vehículo (015)
    public const string VehiculoReparacion = "vehiculo_reparacion";
    // Financiamiento por plazos del dealer (016)
    public const string VentaPlazo = "venta_plazo";
    public const string VentaPlazoPago = "venta_plazo_pago";
    /// <summary>Expediente digital: documentos de una venta o de un prestamo (018/026).</summary>
    /// <summary>Copia congelada de las partes del pagare notarial (045).</summary>
    public const string PrestamoActa = "prestamo_acta";
    public const string Documento = "documento";
    /// <summary>Historial de reportes de bugs/cambios al técnico (053).</summary>
    public const string ReporteBug = "reporte_bug";
}
