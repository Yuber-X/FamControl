using FAControl.Models;

namespace FAControl.ViewModels.Importacion;

/// <summary>Los contratos de un préstamo ya registrado, listos para la vista previa.</summary>
/// <param name="Codigo">P-0001: el préstamo, para elegirlo en la ventana.</param>
public sealed record ContratoParaImprimir(string Codigo, PagareNotarialImpreso Contrato, DuenoExpediente Dueno);
