using System.Globalization;
using System.Net;
using System.Text.Json;
using LigaCup.API.Endpoints;
using LigaCup.API.Payments;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API;

internal sealed class MailRenderer(LigaCupContext db, AccountLaunch accounts, PaymentPolicy payments, MailProofs proofs)
{
    internal static string Clean(string value) => string.Concat(value.Where(c => !char.IsControl(c) &&
        CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format)).Trim();

    internal async Task<AccountMessage?> Render(Notification n, CancellationToken ct)
    {
        if (!AccountAddress.Valid(n.Recipient) || n.TemplateVersion != 1) return null;
        var now = db.Now();
        var en = n.Language == "en";
        string T(string da, string english) => en ? english : da;
        var origin = accounts.Enabled ? accounts.Origin : payments.ReturnOrigin;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var web) || web.Scheme is not ("http" or "https") ||
            web.UserInfo != "" || origin != web.GetLeftPart(UriPartial.Authority) ||
            !web.IsLoopback && origin != StagingAccess.WebOrigin) return null;
        if (n.Kind is MailKind.Verify or MailKind.Reset or MailKind.ChangeEmail)
        {
            var purpose = Enum.Parse<AccountPurpose>(n.Kind.ToString());
            var grant = await db.AccountTokens.Include(t => t.User).SingleOrDefaultAsync(t => t.UserId == n.UserId &&
                t.Digest == n.ProofDigest && t.Purpose == purpose && t.ExpiresUtc > now && db.AvailableUsers.Any(u => u.Id == t.UserId), ct);
            if (!accounts.Enabled || grant == null || grant.Address != n.Recipient ||
                purpose != AccountPurpose.ChangeEmail && grant.User.Email?.ToLowerInvariant() != n.Recipient ||
                purpose == AccountPurpose.Reset && grant.User.VerifiedUtc == null ||
                purpose == AccountPurpose.Verify && grant.User.VerifiedUtc != null ||
                await db.Users.AnyAsync(u => u.Id != n.UserId && (u.Username.ToLower() == n.Recipient ||
                    u.EmailKey == n.Recipient || u.Email != null && u.Email.ToLower() == n.Recipient), ct)) return null;
            var minutes = Math.Max(1, (int)Math.Ceiling((grant.ExpiresUtc - now).TotalMinutes));
            return AccountTemplate.Render(accounts, n.Recipient, purpose, n.Language, proofs.Open(n), minutes,
                accounts.Staging && AccountAddress.External(n.Recipient) ? null : grant.User.FirstName);
        }
        var card = new MailCard(n);
        if (n.Kind == MailKind.HelperInvitation)
        {
            if (!(accounts.Local || accounts.Staging && n.State == MailState.Scheduled && n.ExpiresUtc > now)
                || !AccountAddress.Synthetic(n.Recipient) || n.SealedProof == null || n.ProofDigest == null)
                return null;
            var d = await db.Duties.WithTargets().Include(d => d.Tournament).SingleOrDefaultAsync(d =>
                d.TournamentId == n.TournamentId && d.Tournament.OrganizationId == n.OrganizationId &&
                d.Email == n.Recipient && d.Digest == n.ProofDigest && d.AcceptedUtc == null && d.RevokedUtc == null, ct);
            var org = await db.Organizations.SingleOrDefaultAsync(o => o.Id == n.OrganizationId && o.IsActive, ct);
            if (org == null || d == null || d.ExpiresUtc <= now ||
                d.Tournament.Status is Domain.Enums.TournamentStatus.Completed or Domain.Enums.TournamentStatus.Archived) return null;
            card.Row(T("Arrangør", "Organizer"), org.Name);
            card.Row(T("Opgave", "Duties"), T("Start kampe, styr uret og registrér mål og slutresultater.",
                "Start matches, control the clock and record goals and final scores."));
            if (d.Entire) card.Note(T("Du hjælper ved hele stævnet.", "You cover the entire tournament."));
            if (d.Pitches.Count > 0) card.Row(T("Baner", "Pitches"), string.Join(", ", d.Pitches.Select(p => p.Code[2..])));
            if (d.Fixtures.Count > 0) card.Row(T("Kampe", "Matches"), string.Join(", ", d.Fixtures.Select(f => "#" + f.MatchId)));
            card.Row(T("Udløber", "Expires"), card.Date(d.ExpiresUtc));
            card.Note(T("Log ind med den inviterede adresse, eller opret en konto uden hold. Linket virker én gang.",
                "Sign in with the invited address or create an account without a team. The link works once."));
            card.Link(T("Åbn invitation", "Open invitation"), origin + "/match-day/invitation#" + proofs.Open(n) + "." + n.Language);
            return card.Build(T("Invitation til kampdagen", "Match day invitation"), d.Tournament.Name);
        }
        if (n.Kind is MailKind.ClubEnquiry or MailKind.EnquiryAcknowledgement)
        {
            var e = await db.Enquiries.AsNoTracking().SingleOrDefaultAsync(e => e.Reference == n.EnquiryReference &&
                e.OrganizationId == n.OrganizationId && db.Organizations.Any(o => o.Id == e.OrganizationId && o.IsActive), ct);
            if (e == null) return null;
            if (n.Kind == MailKind.EnquiryAcknowledgement)
            {
                if (!accounts.Local || e.Email != n.Recipient || !AccountAddress.Synthetic(n.Recipient)) return null;
                card.Note(T("Vi har modtaget din henvendelse. Du kan bruge referencen, når du kontakter os.",
                    "We’ve received your enquiry. Please use the reference when contacting us."));
                if (e.Club != null) card.Row(T("Klub", "Club"), e.Club);
                card.Link(T("Kontakt LIGA CUP", "Contact LIGA CUP"), origin + T("/kontakt", "/contact"));
                return card.Build(T("Tak for din henvendelse til LIGA CUP", "Thank you for contacting LIGA CUP"), e.Reference);
            }
            var recipients = await MailRoutes.Resolve(db, e.OrganizationId, 0, n.Kind, ct);
            if (!recipients.Any(x => x.Contact.Id == n.ContactId && x.Contact.Email == n.Recipient)) return null;
            card.Row(T("Emne", "Subject"), e.Type switch
            {
                "Tournament" => T("Planlægning af fodboldstævne", "Tournament organization"),
                "General" => T("Generelt spørgsmål", "General enquiry"),
                _ => T("Andet", "Other")
            });
            card.Row(T("Kontaktperson", "Contact person"), e.Name);
            card.Row(T("E-mail", "Email address"), e.Email);
            if (e.Phone != null) card.Row(T("Telefon", "Phone"), e.Phone);
            if (e.Area != null) card.Row(T("By eller område", "City or area"), e.Area);
            if (e.PreferredDate is { } date) card.Row(T("Ønsket dato", "Preferred date"), date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (e.Teams != null) card.Row(T("Antal hold", "Teams"), e.Teams.Value.ToString(CultureInfo.InvariantCulture));
            if (e.Ages != null) card.Row(T("Aldersgrupper", "Age groups"), e.Ages);
            if (e.Format != null) card.Row(T("Spillested", "Setting"), e.Format == "Indoor" ? T("Indendørs", "Indoor") : T("Udendørs", "Outdoor"));
            if (e.Message != null)
            {
                card.Section(T("Besked", "Message"));
                card.Quoted(e.Message);
            }
            card.Link(T("Åbn henvendelser", "Open enquiries"), origin + "/admin/org/enquiries");
            return card.Build(T("Ny henvendelse fra ", "New enquiry from ") + (e.Club ?? e.Name), e.Reference);
        }
        if (n.UserId != null)
        {
            if (!accounts.Enabled || !await db.Users.AnyAsync(u => u.Id == n.UserId &&
                (n.Kind == MailKind.PreviousAddress || u.Email == n.Recipient && u.VerifiedUtc != null), ct)) return null;
            var title = n.Kind == MailKind.PasswordChanged
                ? T("Din adgangskode er ændret", "Your password has changed")
                : T("Din e-mailadresse er ændret", "Your email address has changed");
            card.Note(n.Kind == MailKind.PreviousAddress
                ? T("Denne adresse er ikke længere knyttet til din LIGA CUP-konto.", "This address is no longer linked to your LIGA CUP account.")
                : T("Vi har opdateret din LIGA CUP-konto og logget dig ud på alle enheder.", "We updated your LIGA CUP account and signed you out on all devices."));
            card.Note(T("Hvis du ikke foretog ændringen, så kontakt os straks på info@ligacupfodbold.dk.",
                "If you didn’t make this change, contact us immediately at info@ligacupfodbold.dk."));
            return card.Build(title, "LIGA CUP");
        }

        var r = await db.Registrations.Include(x => x.Entries).SingleOrDefaultAsync(x => x.Id == n.RegistrationId &&
            x.OrganizationId == n.OrganizationId && x.TournamentId == n.TournamentId &&
            db.Organizations.Any(o => o.Id == x.OrganizationId && o.IsActive) &&
            db.Tournaments.Any(t => t.Id == x.TournamentId && t.OrganizationId == x.OrganizationId), ct);
        if (r == null) return null;
        var organizer = n.ContactId != null;
        if (organizer)
        {
            var routes = await MailRoutes.Resolve(db, r.OrganizationId, r.TournamentId, n.Kind, ct);
            if (!routes.Any(x => x.Contact.Id == n.ContactId && x.Contact.Email == n.Recipient)) return null;
        }
        else if (r.Email != n.Recipient) return null;
        var f = await PaymentLedger.Books(db).SingleOrDefaultAsync(b => b.RegistrationId == r.Id && b.Realm == payments.Realm, ct);
        if (n.Kind == MailKind.GuestRecovery)
        {
            var grant = await db.Set<CheckoutRecovery>().FindAsync([r.Id], ct);
            if (!payments.Local || !accounts.Local || f?.GuestDigest == null || r.Source != RegistrationSource.Online ||
                r.Entries.Any(e => e.SubmittedById.HasValue) || grant?.LinkDigest == null || grant.LinkDigest != n.ProofDigest ||
                grant.ContactDigest != GuestRecovery.Contact(r) || !(grant.LinkExpiresUtc > now)) return null;
            var url = $"{origin}/checkout/recover#{r.Reference}.{proofs.Open(n)}";
            card.Note(T("Bekræft i browseren for at se din tilmelding. Linket virker én gang. Se bort fra mailen, hvis du ikke har bedt om den.",
                "Confirm in your browser to view your registration. This link works once. Ignore this email if you didn’t request it."));
            card.Row(T("Udløber", "Expires"), card.Date(grant.LinkExpiresUtc.Value));
            card.Link(T("Åbn tilmelding", "Open registration"), url);
            return card.Build(T("Se din tilmelding", "View your registration"), r.Reference) with { Action = url };
        }

        var info = JsonSerializer.Deserialize<RegistrationEvent>(r.EventSnapshot)!;
        var slug = await db.PublishedTournaments.Where(t => t.Id == r.TournamentId && t.OrganizationId == r.OrganizationId)
            .Select(t => t.Slug).SingleOrDefaultAsync(ct);
        var team = r.Entries.SingleOrDefault(e => e.Id == n.EntryId);
        if (n.EntryId != null && team == null) return null;
        if (n.Kind is MailKind.Confirmed or MailKind.OfferAccepted && team?.Allocation != AllocationStatus.Accepted ||
            n.Kind == MailKind.Waiting && team?.Allocation != AllocationStatus.Waiting ||
            n.Kind == MailKind.Offer && (slug == null || team?.Allocation != AllocationStatus.Offered ||
                team.OfferKeyHash != n.ProofDigest || !(team.ExpiresUtc > now))) return null;
        var titleText = n.Kind switch
        {
            MailKind.Registration => organizer ? T("Ny tilmelding", "New registration") : T("Vi har modtaget din tilmelding", "Registration received"),
            MailKind.Confirmed => T("Din plads er bekræftet", "Your place is confirmed"),
            MailKind.OfferAccepted => T("Tilbud accepteret · plads bekræftet", "Offer accepted · place confirmed"),
            MailKind.Waiting => T("Hold på venteliste", "Team on the waiting list"),
            MailKind.Offer => T("Der er en ledig plads", "A place is available"),
            MailKind.OfferExpired => T("Tilbuddet er udløbet", "Your offer has expired"),
            MailKind.OfferDeclined => T("Pladsen er afslået", "Place declined"),
            MailKind.CheckoutExpired => T("Reservationen er udløbet", "Reservation expired"),
            MailKind.Cancelled => T("Tilmelding annulleret", "Registration cancelled"),
            MailKind.Rejected => T("Tilmelding afvist", "Registration declined"),
            MailKind.Payment => T("Betaling modtaget", "Payment received"),
            MailKind.Refund => T("Beløb refunderet", "Refund completed"),
            MailKind.Review => T("Betaling til gennemgang", "Payment needs review"),
            _ => throw new InvalidOperationException()
        };
        var financial = n.Kind is MailKind.Payment or MailKind.Refund or MailKind.Review or MailKind.CheckoutExpired;
        card.Test = financial || !organizer && f != null && f.Obligations.Any(o => o.Amount > 0 || f.Total(o, MovementKind.Capture) > 0);
        card.Row(T("Tilmelding", "Registration"), r.Reference);
        if (info.TournamentDateUtc.HasValue) card.Row(T("Stævnedato", "Tournament date"), card.Date(info.TournamentDateUtc.Value, false));
        if (!string.IsNullOrWhiteSpace(info.Venue)) card.Row(T("Spillested", "Venue"), info.Venue);
        card.Row(T("Klub", "Club"), r.Club);
        if (n.Receipt != null)
        {
            var saved = await db.Set<PaymentReceipt>().SingleAsync(s => s.Reference == n.Receipt && s.RegistrationId == r.Id, ct);
            var d = JsonSerializer.Deserialize<ReceiptData>(saved.Snapshot)!;
            card.Row(T("Kvittering", "Receipt"), d.Reference);
            if (d.Original != null) card.Row(T("Oprindelig kvittering", "Original receipt"), d.Original);
            card.Row(T("Bogført", "Recorded"), card.Date(d.AtUtc));
            card.Row(T("Betalingsform", "Method"), (d.Simulation ? T("Simuleret", "Simulated") : "Sandbox") +
                (d.Method == "mobilepay" ? " MobilePay" : d.Method == "card" ? T(" kort", " card") : ""));
            foreach (var l in d.Lines)
                card.Row($"{l.Name} · {l.Category}", card.Money(l.AppliedMinor, d.Currency));
            card.Row(d.Refund ? T("Refunderet", "Refunded") : d.Additional ? T("Ekstra betaling", "Additional payment") :
                d.DueMinor > 0 ? T("Delbetaling", "Partial payment") : T("Betalt", "Paid"), card.Money(d.AmountMinor, d.Currency), true);
            card.Row(T("Netto betalt", "Net paid"), card.Money(d.NetMinor, d.Currency));
            card.Row(T("Restbeløb ved bogføring", "Balance at the time"), card.Money(d.DueMinor, d.Currency));
            card.Note(T("Kvitteringen viser posteringen på betalingstidspunktet. Den er ikke en faktura.",
                "This receipt records the transaction at the time it was posted. It is not an invoice."));
        }
        var entries = r.Entries.Where(e => team == null || e.Id == team.Id).OrderBy(e => e.Id).ToArray();
        card.Section(T("Aktuel holdstatus", "Current team status"));
        var configs = f == null ? [] : await payments.Active(db, r.OrganizationId, ct);
        var uncertain = (!organizer || financial) && f?.Attempts.Any(a => a.Unresolved || a.ReviewReason != null) == true;
        foreach (var e in entries)
        {
            var status = e.Allocation switch
            {
                AllocationStatus.Accepted => T("Plads bekræftet", "Place confirmed"),
                AllocationStatus.Waiting => T("Venteliste", "Waiting list"),
                AllocationStatus.Offered => T("Plads tilbudt", "Place offered"),
                AllocationStatus.Cancelled => T("Annulleret", "Cancelled"),
                AllocationStatus.Declined => T("Afslået", "Declined"),
                AllocationStatus.Expired => T("Udløbet", "Expired"),
                _ => T("Afventer bekræftelse", "Awaiting confirmation")
            };
            var fee = e.Allocation is AllocationStatus.Waiting or AllocationStatus.Offered
                ? T("Gebyr ved accept", "Fee if accepted") : T("Deltagergebyr", "Entry fee");
            card.Row($"{e.Name} · {e.Category}", status);
            if (!organizer || financial) card.Row(fee, card.Money(e.CurrentFeeMinor, e.Currency));
        }
        if (entries.Any(e => e.Allocation == AllocationStatus.Waiting))
            card.Note(T("Ventelisten giver ingen garanti for en plads. Du betaler ikke for at stå på listen.",
                "A place on the waiting list is free and does not guarantee participation."));
        if (n.Kind == MailKind.Offer)
        {
            card.Row(T("Svar senest", "Reply by"), card.Date(team!.ExpiresUtc!.Value), true);
            card.Note(T("Åbn tilbuddet og bekræft dit valg. Et eventuelt gebyr betales først efter accept.",
                "Open the offer and confirm your choice. Any applicable fee is payable after acceptance."));
            card.Link(T("Acceptér eller afslå", "Accept or decline"), origin + "/registration/place-offer#" + proofs.Open(n));
        }
        if (n.Kind is MailKind.CheckoutExpired or MailKind.OfferExpired or MailKind.OfferDeclined)
            card.Note(T("Pladsen er ikke længere reserveret. Kontakt arrangøren om mulighederne.",
                "The place is no longer reserved. Contact the organizer about availability."));
        if (n.Kind is MailKind.Cancelled or MailKind.Rejected)
            card.Note(T("Arrangøren vurderer eventuel refundering separat.", "The organizer assesses any refund separately."));
        if (n.Kind == MailKind.Refund)
            card.Note(T("Refunderingen ændrer ikke i sig selv holdets plads.", "The refund itself does not change your team’s place."));
        if (f != null && (!organizer || financial))
        {
            foreach (var group in f.Obligations.GroupBy(o => o.Currency))
            {
                var due = group.Sum(f.Due);
                var captured = group.Sum(o => f.Total(o, MovementKind.Capture));
                var returned = group.Sum(o => f.Total(o, MovementKind.Refund));
                if (captured > 0 && !financial) card.Row(T("Netto betalt", "Net paid"), card.Money(captured - returned, group.Key));
                if (due > 0 && !uncertain && configs.Any(c => PaymentSummary.Supports(c, group.Key, due)))
                    card.Row(T("Mangler at betale", "Outstanding payment"), card.Money(due, group.Key), true);
                else if (due > 0 && !uncertain) card.Note(T("Kontakt arrangøren om betaling.", "Contact the organizer about payment."));
            }
        }
        if (uncertain || n.Kind == MailKind.Review)
            card.Note(T("Betalingen skal kontrolleres. Betal ikke igen, før status er afklaret.",
                "The payment needs checking. Do not pay again until its status is clear."));
        else if (entries.Any(e => e.Allocation == AllocationStatus.Submitted))
            card.Note(organizer ? T("Gennemgå hold med uafklaret deltagelse.", "Review teams awaiting confirmation.") :
                T("Hold med status ‘Afventer bekræftelse’ får særskilt besked, når pladsen er bekræftet.",
                "Teams awaiting confirmation will receive a separate message when their place is confirmed."));
        if (!organizer)
        {
            if (r.Entries.Any(e => e.SubmittedById != null)) card.Link(T("Min konto", "My account"), origin + "/account");
            else if (f?.GuestDigest != null && accounts.Local) card.Link(T("Find tilmelding", "Recover registration"), origin + "/checkout/recover");
            else if (f?.GuestDigest != null) card.Note(T("Brug den oprindelige fane til din betalingsoversigt.", "Use the original tab to view your payment summary."));
            foreach (var contact in info.Contacts.Where(AccountAddress.Valid)) card.Row(T("Arrangør", "Organizer"), contact);
        }
        if (slug != null) card.Link(T("Se stævnet", "View tournament"), origin + "/" + Uri.EscapeDataString(slug));
        return card.Build(titleText, info.Title);
    }
}

internal sealed class MailCard(Notification n)
{
    private readonly List<string> text = [];
    private readonly List<string> html = [];
    // The portable ReleaseDb and API binaries use invariant globalization.
    private readonly NumberFormatInfo culture = new()
    {
        NumberDecimalSeparator = n.Language == "en" ? "." : ",",
        NumberGroupSeparator = n.Language == "en" ? "," : "."
    };
    private bool primary;
    private string? action;
    public bool Test { get; set; }
    private static string E(string value) => WebUtility.HtmlEncode(MailRenderer.Clean(value));
    public string Money(long minor, string currency) => (minor / 100m).ToString("N2", culture) + " " + currency;
    public string Date(DateTime value, bool time = true)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Romance Standard Time" : "Europe/Copenhagen");
        var local = TimeZoneInfo.ConvertTimeFromUtc(value, zone);
        var en = n.Language == "en";
        var months = (en ? "Jan Feb Mar Apr May Jun Jul Aug Sep Oct Nov Dec" : "jan. feb. mar. apr. maj jun. jul. aug. sep. okt. nov. dec.").Split(' ');
        return local.Day + (en ? " " : ". ") + months[local.Month - 1] + " " + local.Year +
            (time ? local.ToString(" HH:mm", CultureInfo.InvariantCulture) + (en ? " (Copenhagen)" : " (København)") : "");
    }

    public void Note(string sentence)
    {
        text.Add(sentence);
        html.Add($"<p style='margin:16px 0;line-height:1.55'>{E(sentence)}</p>");
    }

    public void Quoted(string message)
    {
        var lines = message.ReplaceLineEndings("\n").Split('\n');
        text.Add(string.Join("\n", lines.Select(line => "> " + MailRenderer.Clean(line))));
        html.Add("<blockquote style='margin:12px 0;border-left:3px solid #85b54a;padding-left:12px'>" +
            string.Join("<br>", lines.Select(E)) + "</blockquote>");
    }

    public void Section(string title)
    {
        text.Add("\n" + title);
        html.Add($"<h2 style='font-size:18px;margin:26px 0 6px'>{E(title)}</h2>");
    }

    public void Row(string label, string value, bool accent = false)
    {
        text.Add($"{MailRenderer.Clean(label)}  ·  {MailRenderer.Clean(value)}");
        html.Add($"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="table-layout:fixed;border-bottom:1px solid #e1e9e3;background:{(accent ? "#e5f8cb" : "#ffffff")}">
            <tr><td width="45%" style="padding:10px 6px;color:#425d53;font-size:14px">{E(label)}</td>
            <td align="right" style="padding:10px 6px;font-weight:bold;font-size:{(accent ? 18 : 15)}px">{E(value)}</td></tr></table>
            """);
    }

    public void Link(string label, string url)
    {
        action ??= label;
        text.Add(label + "\n" + url);
        html.Add(primary ? $"<p><a style='color:#075443' href='{E(url)}'>{E(label)}</a></p>" : $"""
            <table role="presentation" cellspacing="0" cellpadding="0" style="margin:22px 0 16px"><tr>
            <td bgcolor="#c1fa63" style="border-radius:8px;mso-padding-alt:14px 20px"><a style="display:inline-block;padding:14px 20px;font-weight:bold;color:#073e32;text-decoration:none" href="{E(url)}">{E(label)} &#8594;</a></td></tr></table>
            """);
        primary = true;
    }

    public AccountMessage Build(string title, string subtitle)
    {
        var test = n.Language == "en" ? "TEST PAYMENT – No real money" : "TESTBETALING – Ingen rigtige penge";
        var banner = Test ? $"<div style='padding:12px;background:#ffedbb;font-size:15px;font-weight:bold'>{test}</div>" : "";
        var subject = MailRenderer.Clean($"{title} · {subtitle}");
        var body = (Test ? test + "\n" : "") + subject + "\n\n" + string.Join("\n", text) + "\n\nLIGA CUP";
        return new(n.Recipient, subject, body, action ?? title, MailLayout.Page(n.Language, title,
            $"<p style='font-size:18px;color:#276452;margin:8px 0 22px'>{E(subtitle)}</p>" + string.Concat(html), banner));
    }
}

internal static class MailLayout
{
    internal static string Page(string lang, string title, string content, string banner = "") => $"""
        <!doctype html><html lang="{lang}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{WebUtility.HtmlEncode(title)}</title></head>
        <body style="margin:0;background:#f3f6f1;color:#103e32;font:16px/1.45 Arial,sans-serif">
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0"><tr><td align="center" style="padding:20px 10px">
        <!--[if mso]><table role="presentation" width="568"><tr><td><![endif]-->
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:568px;table-layout:fixed;background:white;text-align:left">
        <tr><td bgcolor="#073e32" style="padding:16px 22px;color:white;border-bottom:4px solid #c1fa63;font-size:21px;font-weight:bold;letter-spacing:1px">
        <img src="cid:crest@ligacupfodbold.dk" alt="" width="44" height="42" style="vertical-align:middle"> &nbsp;LIGA CUP</td></tr>
        <tr><td style="overflow-wrap:anywhere;word-break:break-word">{banner}<div style="padding:24px 20px">
        <h1 style="font-size:25px;line-height:1.2;margin:0">{WebUtility.HtmlEncode(title)}</h1>{content}</div></td></tr></table>
        <!--[if mso]></td></tr></table><![endif]-->
        </td></tr></table></body></html>
        """;
}
