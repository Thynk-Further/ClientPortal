using Application.Abstractions;
using Application.Notifications.Abstractions;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using System.Net;
using System.Net.Sockets;

namespace Infrastructure.Notifications;

public sealed class EmailNotificationService : INotificationChannelHandler
{
    private const string EmailTemplate =
        """
        <!doctype html>
        <html>
        <body style="font-family:Arial,Helvetica,sans-serif;background:#f8fafc;padding:24px;">
          <div style="max-width:640px;margin:0 auto;background:#ffffff;border-radius:8px;overflow:hidden;border:1px solid #e2e8f0;">
            <div style="padding:16px 20px;background:{{BrandColour}};color:#ffffff;">
              {{!LogoHtml}}
              <h2 style="margin:8px 0 0 0;font-size:20px;">{{Subject}}</h2>
            </div>
            <div style="padding:20px;color:#0f172a;line-height:1.5;">
              {{!BodyHtml}}
            </div>
          </div>
        </body>
        </html>
        """;

    private readonly EmailNotificationOptions _options;
    private readonly ICurrentTenant _currentTenant;
    private readonly INotificationTemplateEngine _templateEngine;
    private readonly ILogger<EmailNotificationService> _logger;

    public EmailNotificationService(
        IOptions<EmailNotificationOptions> options,
        ICurrentTenant currentTenant,
        INotificationTemplateEngine templateEngine,
        ILogger<EmailNotificationService> logger)
    {
        _options = options.Value;
        _currentTenant = currentTenant;
        _templateEngine = templateEngine;
        _logger = logger;
    }

    public NotificationChannel Channel => NotificationChannel.Email;

    public async Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Email notifications are disabled. Skipping recipient {Recipient}.", message.Recipient);
            return;
        }

        MimeMessage email = BuildEmailMessage(message);
        SecureSocketOptions socketOptions = _options.UseSsl
            ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.StartTls;

        using SmtpClient smtpClient = new();
        await ConnectPreferringIpv4Async(smtpClient, socketOptions, cancellationToken);

        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            await smtpClient.AuthenticateAsync(_options.Username, _options.Password, cancellationToken);
        }

        await smtpClient.SendAsync(email, cancellationToken);
        await smtpClient.DisconnectAsync(true, cancellationToken);
    }

    private async Task ConnectPreferringIpv4Async(
        SmtpClient smtpClient,
        SecureSocketOptions socketOptions,
        CancellationToken cancellationToken)
    {
        // Docker Desktop often resolves SMTP hosts to IPv6 first while the container has no
        // usable IPv6 route, which surfaces as SocketException "Network is unreachable".
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(_options.SmtpHost, cancellationToken);
        IPAddress? ipv4 = Array.Find(addresses, static address => address.AddressFamily == AddressFamily.InterNetwork);
        if (ipv4 is null)
        {
            await smtpClient.ConnectAsync(_options.SmtpHost, _options.SmtpPort, socketOptions, cancellationToken);
            return;
        }

        Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(ipv4, _options.SmtpPort, cancellationToken);
            // MailKit takes ownership of the socket for the SMTP session lifetime.
            await smtpClient.ConnectAsync(socket, _options.SmtpHost, _options.SmtpPort, socketOptions, cancellationToken);
            socket = null!;
        }
        finally
        {
            socket?.Dispose();
        }
    }

    private MimeMessage BuildEmailMessage(NotificationMessage message)
    {
        MimeMessage email = new();
        email.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        email.To.Add(MailboxAddress.Parse(message.Recipient));
        email.Subject = message.Subject;

        string html = BuildBrandedHtmlBody(message);
        BodyBuilder bodyBuilder = new()
        {
            HtmlBody = html,
            TextBody = message.Body
        };

        TryAddAttachmentFromMetadata(message, bodyBuilder);
        email.Body = bodyBuilder.ToMessageBody();

        return email;
    }

    private static void TryAddAttachmentFromMetadata(NotificationMessage message, BodyBuilder bodyBuilder)
    {
        if (message.Metadata is null)
        {
            return;
        }

        if (!message.Metadata.TryGetValue("attachment.fileName", out string? fileName)
            || string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        if (!message.Metadata.TryGetValue("attachment.base64", out string? attachmentBase64)
            || string.IsNullOrWhiteSpace(attachmentBase64))
        {
            return;
        }

        string contentType = message.Metadata.TryGetValue("attachment.contentType", out string? rawContentType)
            && !string.IsNullOrWhiteSpace(rawContentType)
            ? rawContentType
            : "application/octet-stream";

        byte[] attachmentBytes = Convert.FromBase64String(attachmentBase64);
        bodyBuilder.Attachments.Add(fileName.Trim(), attachmentBytes, ContentType.Parse(contentType));
    }

    private string BuildBrandedHtmlBody(NotificationMessage message)
    {
        string brandColour = ResolveBrandColour(message);
        string? logoUrl = ResolveLogoUrl(message);

        string encodedBody = WebUtility.HtmlEncode(message.Body).Replace("\n", "<br/>", StringComparison.Ordinal);
        string logoHtml = string.IsNullOrWhiteSpace(logoUrl)
            ? string.Empty
            : $"""<img src="{WebUtility.HtmlEncode(logoUrl)}" alt="Tenant logo" style="max-height:48px;" />""";

        Dictionary<string, string> bindings = new(StringComparer.Ordinal)
        {
            ["BrandColour"] = brandColour,
            ["LogoHtml"] = logoHtml,
            ["Subject"] = message.Subject,
            ["BodyHtml"] = encodedBody
        };

        return _templateEngine.RenderHtml(EmailTemplate, bindings);
    }

    private string ResolveBrandColour(NotificationMessage message)
    {
        if (message.Metadata is not null
            && message.Metadata.TryGetValue("brand.colour", out string? metadataColour)
            && !string.IsNullOrWhiteSpace(metadataColour))
        {
            return metadataColour.Trim();
        }

        return _currentTenant.Settings?.BrandColour ?? "#2563EB";
    }

    private string? ResolveLogoUrl(NotificationMessage message)
    {
        if (message.Metadata is not null
            && message.Metadata.TryGetValue("brand.logoUrl", out string? metadataLogoUrl)
            && !string.IsNullOrWhiteSpace(metadataLogoUrl))
        {
            return metadataLogoUrl.Trim();
        }

        return _currentTenant.Settings?.LogoUrl;
    }
}
