namespace FAControl.ViewModels.Importacion;

/// <summary>
/// Qué hacer con un archivo cuando ya hay otro cargado (pedido 2026-09-14: los
/// datos del cliente y del préstamo pueden venir en archivos distintos).
/// </summary>
public enum ModoImportacion
{
    /// <summary>Empezar de cero con el archivo nuevo (se pierde lo no registrado).</summary>
    Nuevo,
    /// <summary>Sumar sus clientes a la lista; la misma cédula completa en vez de duplicar.</summary>
    AgregarClientes,
    /// <summary>Completar el cliente que está en pantalla (y su préstamo).</summary>
    CompletarActual
}
