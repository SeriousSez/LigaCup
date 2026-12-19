using System.Net;
using LigaCup.Domain.Entities;

namespace LigaCup.API;

internal static class AccountTemplate
{
    internal static AccountMessage Render(AccountLaunch launch, string address, AccountPurpose purpose,
        string language, string token, int minutes, string? firstName)
    {
        var en = language == "en";
        var (route, subject, action, intro, ignore) = purpose switch
        {
            AccountPurpose.Verify => ("verify",
                en ? "Verify your email address with LIGA CUP" : "Bekræft din e-mail hos LIGA CUP",
                en ? "Verify your email" : "Bekræft din e-mail",
                en ? "Welcome to LIGA CUP. Confirm your email address to start managing your teams and registrations."
                   : "Velkommen til LIGA CUP. Bekræft din e-mailadresse for at få adgang til dine hold og tilmeldinger.",
                en ? "If you didn’t create this account, you can ignore this email."
                   : "Hvis du ikke har oprettet kontoen, kan du se bort fra denne mail."),
            AccountPurpose.Reset => ("reset",
                en ? "Reset your LIGA CUP password" : "Nulstil din adgangskode hos LIGA CUP",
                en ? "Reset your password" : "Nulstil din adgangskode",
                en ? "We received a request to reset your LIGA CUP password. Follow the link to choose a new password."
                   : "Vi har modtaget en anmodning om at nulstille din adgangskode hos LIGA CUP. Følg linket for at vælge en ny adgangskode.",
                en ? "If you didn’t request a reset, ignore this email. Your password will stay the same."
                   : "Hvis du ikke har bedt om en ny adgangskode, kan du se bort fra mailen. Din adgangskode forbliver den samme."),
            AccountPurpose.ChangeEmail => ("confirm-email",
                en ? "Confirm your new email address with LIGA CUP" : "Bekræft din nye e-mail hos LIGA CUP",
                en ? "Confirm new address" : "Bekræft ny adresse",
                en ? "Someone requested this address for a LIGA CUP account. Confirm it to use it the next time you sign in."
                   : "Vi har modtaget en anmodning om at bruge denne e-mailadresse hos LIGA CUP. Bekræft adressen for at bruge den ved næste login.",
                en ? "If you didn’t request this change, ignore this email. The current address will stay in use."
                   : "Hvis du ikke har bedt om ændringen, kan du se bort fra mailen. Den nuværende adresse bevares."),
            _ => throw new ArgumentOutOfRangeException(nameof(purpose))
        };
        var lang = en ? "en" : "da";
        var link = $"{launch.Origin}/account/{route}#{token}.{lang}";
        var greeting = en ? "Hello" : "Hej";
        if (purpose != AccountPurpose.ChangeEmail && firstName is { Length: > 0 and <= 60 } &&
            firstName.All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '’'))
            greeting += " " + firstName;
        var expiry = minutes == 1440
            ? en ? "This link expires in 24 hours." : "Linket udløber om 24 timer."
            : en ? $"This link expires in {minutes} minutes." : $"Linket udløber om {minutes} minutter.";
        var fallback = en ? "If the button doesn’t work, copy this link into your browser."
            : "Hvis knappen ikke virker, kan du kopiere linket til din browser.";
        var body = $"{greeting}! {intro}\n\n{link}\n\n{expiry} {ignore}\n\nLIGA CUP";
        static string E(string text) => WebUtility.HtmlEncode(text);
        var html = $"""
            <!doctype html>
            <html lang="{lang}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{E(subject)}</title></head>
            <body style="margin:0;background:#f4f6f1;color:#173c31;font:16px/1.55 Arial,sans-serif">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0"><tr><td align="center" style="padding:20px 10px">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;table-layout:fixed;background:#ffffff;text-align:left">
            <tr><td bgcolor="#073e32" style="padding:20px 24px;color:#ffffff;border-bottom:4px solid #c1fa63;font-size:21px;font-weight:bold;letter-spacing:1px">LIGA CUP</td></tr>
            <tr><td style="padding:24px">
            <h1 style="font-size:24px;line-height:1.25;margin:0 0 20px">{E(action)}</h1>
            <p>{E(greeting)},</p><p>{E(intro)}</p>
            <table role="presentation" cellpadding="0" cellspacing="0"><tr><td bgcolor="#073e32" style="border-radius:6px;mso-padding-alt:14px 20px">
            <a href="{E(link)}" style="display:inline-block;padding:14px 20px;color:#ffffff;font-weight:bold;text-decoration:none">{E(action)}</a>
            </td></tr></table>
            <p><strong>{E(expiry)}</strong></p><p>{E(ignore)}</p>
            <p style="border-top:1px solid #dfe7df;padding-top:16px;font-size:14px">{E(fallback)}</p>
            <a style="color:#105b45;font-size:14px;overflow-wrap:anywhere;word-break:break-all" href="{E(link)}">{E(link)}</a>
            </td></tr></table></td></tr></table></body></html>
            """;
        return new(address, subject, body, action, html);
    }
}
