using System.Text;
using LightMail.Core.Models;

namespace LightMail.Core.Calendar;

public static class VCardParser
{
    public static IReadOnlyList<ContactEntity> Parse(string vcfContent)
    {
        if (string.IsNullOrWhiteSpace(vcfContent))
        {
            return [];
        }

        var unfolded = vcfContent
            .Replace("\r\n ", string.Empty)
            .Replace("\r\n\t", string.Empty)
            .Replace("\n ", string.Empty)
            .Replace("\n\t", string.Empty);

        var lines = unfolded.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
        var contacts = new List<ContactEntity>();
        ContactEntity? current = null;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Equals("BEGIN:VCARD", StringComparison.OrdinalIgnoreCase))
            {
                current = new ContactEntity();
                continue;
            }

            if (line.Equals("END:VCARD", StringComparison.OrdinalIgnoreCase) && current is not null)
            {
                if (!string.IsNullOrWhiteSpace(current.EmailAddress))
                {
                    if (string.IsNullOrWhiteSpace(current.DisplayName))
                    {
                        current.DisplayName = current.EmailAddress;
                    }

                    contacts.Add(current);
                }

                current = null;
                continue;
            }

            if (current is null)
            {
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var propName = line[..colon].Split(';')[0].ToUpperInvariant();
            var value = line[(colon + 1)..].Replace(@"\n", "\n").Replace(@"\,", ",").Replace(@"\;", ";").Trim();

            switch (propName)
            {
                case "FN":
                    current.DisplayName = value;
                    break;
                case "EMAIL" when string.IsNullOrWhiteSpace(current.EmailAddress):
                    current.EmailAddress = value;
                    break;
                case "TEL" when string.IsNullOrWhiteSpace(current.PhoneNumber):
                    current.PhoneNumber = value;
                    break;
                case "ORG":
                    current.Company = value.Split(';')[0].Trim();
                    break;
                case "TITLE":
                    current.JobTitle = value;
                    break;
                case "NOTE":
                    current.Notes = value;
                    break;
            }
        }

        return contacts;
    }

    public static string Export(ContactEntity contact)
    {
        var sb = new StringBuilder();
        sb.AppendLine("BEGIN:VCARD");
        sb.AppendLine("VERSION:3.0");
        sb.AppendLine($"FN:{contact.DisplayName}");
        sb.AppendLine($"EMAIL;TYPE=INTERNET:{contact.EmailAddress}");
        if (!string.IsNullOrWhiteSpace(contact.PhoneNumber))
        {
            sb.AppendLine($"TEL;TYPE=CELL:{contact.PhoneNumber}");
        }

        if (!string.IsNullOrWhiteSpace(contact.Company))
        {
            sb.AppendLine($"ORG:{contact.Company}");
        }

        if (!string.IsNullOrWhiteSpace(contact.JobTitle))
        {
            sb.AppendLine($"TITLE:{contact.JobTitle}");
        }

        if (!string.IsNullOrWhiteSpace(contact.Notes))
        {
            sb.AppendLine($"NOTE:{contact.Notes.Replace("\r\n", @"\n").Replace("\n", @"\n")}");
        }

        sb.AppendLine("END:VCARD");
        return sb.ToString();
    }
}
