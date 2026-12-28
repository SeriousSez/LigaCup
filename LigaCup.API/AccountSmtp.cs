using LigaCup.Infrastructure.Configuration;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace LigaCup.API;

internal interface IAccountSmtp
{
    Task<Submission> Submit(StagingMailSettings settings, AccountMessage message, string reviewId, CancellationToken stopping);
}

internal sealed class AccountSmtp(ILogger<AccountSmtp> logger) : IAccountSmtp
{
    internal static MimeMessage Compose(StagingMailSettings settings, AccountMessage message)
    {
        var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress(settings.DisplayName, settings.Sender));
        if (settings.ReplyTo != null) mail.ReplyTo.Add(new MailboxAddress(settings.DisplayName, settings.ReplyTo));
        mail.To.Add(new MailboxAddress("", message.To));
        mail.Subject = message.Subject;
        var body = new BodyBuilder { TextBody = message.Body, HtmlBody = message.Html };
        if (message.Html?.Contains("cid:crest@ligacupfodbold.dk") == true)
        {
            using var image = typeof(AccountSmtp).Assembly.GetManifestResourceStream("LigaCup.Crest")!;
            body.LinkedResources.Add("liga-cup.png", image).ContentId = "crest@ligacupfodbold.dk";
        }
        mail.Body = body.ToMessageBody();
        return mail;
    }

    public Task<Submission> Submit(StagingMailSettings settings, AccountMessage message, string reviewId, CancellationToken stopping)
    {
        settings.Validate();
        if (settings.Mode != "StagingSmtp" || !AccountAddress.External(message.To))
            return Task.FromResult(Submission.PolicyBlocked);
        var submitting = false;
        return Attempt(async ct =>
        {
            using var mail = Compose(settings, message);
            mail.MessageId = $"liga-staging-{reviewId}@ligacupfodbold.dk";
            using var client = new SmtpClient { Timeout = settings.TimeoutSeconds * 1000 };
            await client.ConnectAsync(settings.Host, settings.Port, SecureSocketOptions.StartTls, ct);
            await client.AuthenticateAsync(settings.User, settings.Password!, ct);
            if (!client.IsSecure || !client.IsAuthenticated) throw new AuthenticationException();
            submitting = true;
            await client.SendAsync(mail, ct);
            // DATA is final. Dispose closes the connection without racing a slow QUIT against the deadline.
        }, TimeSpan.FromSeconds(settings.TimeoutSeconds), stopping, () => submitting);
    }

    internal async Task<Submission> Attempt(Func<CancellationToken, Task> send, TimeSpan timeout, CancellationToken stopping, Func<bool>? submitting = null)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        limit.CancelAfter(timeout);
        Submission result;
        try
        {
            await send(limit.Token).WaitAsync(limit.Token);
            result = Submission.Accepted;
        }
        catch (Exception ex)
        {
            result = ex switch
            {
                _ when submitting?.Invoke() == true && ex is not SmtpCommandException => Submission.Uncertain,
                _ when limit.IsCancellationRequested => Submission.Timeout,
                TimeoutException or OperationCanceledException => Submission.Timeout,
                AuthenticationException or MailKit.ServiceNotAuthenticatedException => Submission.AuthenticationFailed,
                SmtpCommandException command when (int)command.StatusCode is >= 400 and < 500 => Submission.TemporaryRejection,
                SmtpCommandException { StatusCode: SmtpStatusCode.AuthenticationRequired } => Submission.AuthenticationFailed,
                SmtpCommandException { ErrorCode: SmtpErrorCode.RecipientNotAccepted } => Submission.RecipientRejected,
                SmtpCommandException => Submission.PermanentRejection,
                IOException or System.Net.Sockets.SocketException or SslHandshakeException
                    or SmtpProtocolException or MailKit.ServiceNotConnectedException => Submission.ConnectionFailed,
                _ => Submission.Failed
            };
        }
        logger.Log(result == Submission.Accepted ? LogLevel.Information : LogLevel.Warning,
            "Account SMTP submission {Outcome}", result);
        return result;
    }
}
