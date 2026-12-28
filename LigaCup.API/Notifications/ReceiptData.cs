using System.Text.Json;
using LigaCup.API.Endpoints;
using LigaCup.API.Payments;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API;

internal sealed record ReceiptLine(string Name, string Category, AllocationStatus Status, long FeeMinor, long AppliedMinor);
internal sealed record ReceiptData(string Reference, string Registration, string Title, DateTime AtUtc, bool Refund,
    bool Simulation, string? Method, string Currency, long AmountMinor, long NetMinor, long DueMinor,
    string? Original, bool Additional, ReceiptLine[] Lines, string[] Contacts)
{
    internal static async Task Record(LigaCupContext db, RegistrationFinance f, PaymentAttempt a, int[] previous,
        MailEvents mail, CancellationToken ct)
    {
        var r = f.Registration;
        foreach (var group in a.Movements.Where(m => m.Kind is MovementKind.Capture or MovementKind.Refund &&
            !previous.Contains(m.Id)).GroupBy(m => new { m.Kind, m.TransactionReference, m.AtUtc }))
        {
            var first = group.Min(m => m.Id);
            var refund = group.Key.Kind == MovementKind.Refund;
            var id = (refund ? "RF-" : "LC-") + first.ToString("D9", System.Globalization.CultureInfo.InvariantCulture);
            var info = JsonSerializer.Deserialize<RegistrationEvent>(r.EventSnapshot)!;
            var lines = f.Obligations.Where(o => o.Currency == a.Currency).OrderBy(o => o.Id).ToArray();
            var originalId = a.Movements.Where(m => m.Kind == MovementKind.Capture).Min(m => (int?)m.Id);
            var original = refund && originalId != null ? await db.Set<PaymentReceipt>().Where(s =>
                s.RegistrationId == r.Id && s.FirstMovementId == originalId).Select(s => s.Reference).SingleOrDefaultAsync(ct) : null;
            var total = lines.Sum(o => f.Total(o, MovementKind.Capture));
            var amount = group.Sum(m => m.AmountMinor);
            var snapshot = new ReceiptData(id, r.Reference, info.Title, group.Key.AtUtc, refund,
                a.Configuration.Mode == MerchantMode.Simulation, PaymentSummary.Method(a), a.Currency, amount,
                total - lines.Sum(o => f.Total(o, MovementKind.Refund)), lines.Sum(o => f.Due(o)), original,
                !refund && total > amount, lines.Select(o =>
                {
                    var team = r.Entries.Single(e => e.Id == o.RegisteredTeamId);
                    return new ReceiptLine(team.Name, team.Category, team.Allocation, o.Amount,
                        group.Where(m => m.ObligationId == o.Id).Sum(m => m.AmountMinor));
                }).Where(l => l.AppliedMinor > 0).ToArray(), info.Contacts);
            db.Add(new PaymentReceipt { Reference = id, FirstMovementId = first, RegistrationId = r.Id,
                Snapshot = JsonSerializer.Serialize(snapshot) });
            await mail.Registration(db, r, refund ? MailKind.Refund : MailKind.Payment, id, ct, receipt: id);
        }
    }

    internal static async Task<Dictionary<int, ReceiptData>> ForRegistration(LigaCupContext db, int registration, CancellationToken ct) =>
        (await db.Set<PaymentReceipt>().AsNoTracking().Where(s => s.RegistrationId == registration).ToListAsync(ct))
            .ToDictionary(s => s.FirstMovementId, s => JsonSerializer.Deserialize<ReceiptData>(s.Snapshot)!);
}
