using System.Globalization;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace LigaCup.API;

internal static class AccountAddress
{
    private static readonly string[] Reserved = ReadDomains();

    private static string[] ReadDomains()
    {
        using var stream = typeof(AccountAddress).Assembly.GetManifestResourceStream("LigaCup.SyntheticDomains")!;
        return JsonSerializer.Deserialize<string[]>(stream)!;
    }

    // Normalize IDN dot variants before deciding whether a destination can ever use SMTP.
    public static bool Valid(string? address)
    {
        if (string.IsNullOrWhiteSpace(address) || address.Length > 200 ||
            !MailAddress.TryCreate(address, out var mail) || mail.Address != address ||
            address.Count(c => c == '@') != 1 || address.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ||
            Encoding.UTF8.GetByteCount(mail.User) > 64 || mail.User.StartsWith('.') || mail.User.EndsWith('.') ||
            mail.User == "*" || mail.User.Contains("..") || mail.User.Any(c => !char.IsLetterOrDigit(c) && !"!#$%&'*+-/=?^_`{|}~.".Contains(c)))
            return false;
        try
        {
            var host = new IdnMapping { UseStd3AsciiRules = true }.GetAscii(mail.Host);
            return host.Contains('.') && !host.EndsWith('.') && Uri.CheckHostName(host) == UriHostNameType.Dns &&
                !host.Split('.').Last().All(char.IsDigit) && Encoding.UTF8.GetByteCount(mail.User) + 1 + host.Length <= 254;
        }
        catch (ArgumentException) { return false; }
    }

    public static bool Synthetic(string? address)
    {
        if (address == null || !Valid(address)) return false;
        var host = new IdnMapping { UseStd3AsciiRules = true }.GetAscii(address[(address.IndexOf('@') + 1)..]);
        return Reserved.Any(domain => host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
    }

    public static bool External(string address) => Valid(address) && !Synthetic(address);
}
