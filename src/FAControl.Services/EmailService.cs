using System.Net;
using System.Net.Mail;
using FAControl.Common;
using Serilog;

namespace FAControl.Services;

/// <summary>
/// Envío de correos por Gmail (SMTP con STARTTLS). Usa la cuenta y la
/// CONTRASEÑA DE APLICACIÓN configuradas (no la contraseña normal de Gmail:
/// Google exige App Password cuando hay verificación en 2 pasos).
///
/// La contraseña de app se guarda cifrada con DPAPI (ver Secreto). Este
/// servicio la recibe ya descifrada de AjustesLocales.
/// </summary>
public class EmailService
{
    private const string Host = "smtp.gmail.com";
    private const int Puerto = 587;   // STARTTLS

    private readonly AjustesLocales _ajustes;

    public EmailService(AjustesLocales ajustes) => _ajustes = ajustes;

    /// <summary>True si hay cuenta y contraseña configuradas.</summary>
    public bool EstaConfigurado =>
        !string.IsNullOrWhiteSpace(_ajustes.GmailRemitente) &&
        !string.IsNullOrWhiteSpace(_ajustes.GmailAppPassword);

    /// <summary>
    /// Envía un correo. Lanza si SMTP falla (el llamador decide cómo avisar).
    ///
    /// Es `virtual` para que los tests puedan sustituirla: sin eso, probar qué
    /// productos entran en el aviso de caducidad o qué clientes reciben
    /// recordatorio exigiría abrir una conexión real a Gmail.
    /// </summary>
    public virtual Task EnviarAsync(string destinatario, string asunto, string cuerpo,
        CancellationToken ct = default)
        => EnviarAsync(destinatario, asunto, cuerpo, null, ct);

    /// <summary>
    /// Envía un correo con archivos adjuntos opcionales (ej. los .md del reporte
    /// al técnico). Lanza si SMTP falla (el llamador decide cómo avisar).
    /// </summary>
    public virtual async Task EnviarAsync(string destinatario, string asunto, string cuerpo,
        IReadOnlyList<string>? adjuntos, CancellationToken ct = default)
    {
        if (!EstaConfigurado)
            throw new InvalidOperationException(
                "El correo no está configurado. Completa la cuenta y la contraseña de aplicación en Configuración.");

        using var mensaje = new MailMessage
        {
            From = new MailAddress(_ajustes.GmailRemitente, _ajustes.NombreNegocio),
            Subject = asunto,
            Body = cuerpo,
            IsBodyHtml = false
        };
        mensaje.To.Add(destinatario);

        var abiertos = new List<Attachment>();
        if (adjuntos is not null)
        {
            foreach (var ruta in adjuntos)
            {
                if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta)) continue;
                var adj = new Attachment(ruta);
                abiertos.Add(adj);
                mensaje.Attachments.Add(adj);
            }
        }

        try
        {
            using var cliente = new SmtpClient(Host, Puerto)
            {
                EnableSsl = true,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Credentials = new NetworkCredential(_ajustes.GmailRemitente, _ajustes.GmailAppPassword)
            };

            await cliente.SendMailAsync(mensaje, ct);
            Log.Information("Correo enviado a {Destinatario}: {Asunto}", destinatario, asunto);
        }
        finally
        {
            foreach (var adj in abiertos) adj.Dispose();
        }
    }
}
