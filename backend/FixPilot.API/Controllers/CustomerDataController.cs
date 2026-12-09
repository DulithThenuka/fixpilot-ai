using System.Text;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:customers.manage")]
[Route("api/customers")]
public sealed class CustomerDataController(FixPilotDbContext db) : ControllerBase
{
    private const long MaximumImportBytes = 2_000_000;
    private const int MaximumImportRows = 500;

    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] string? search,
        [FromQuery] CustomerType? type,
        [FromQuery] CustomerStatus? status,
        [FromQuery] string? industry)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var query = db.Customers.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(item => item.Name.ToLower().Contains(term) ||
                (item.Email != null && item.Email.ToLower().Contains(term)) ||
                item.Reference.ToLower().Contains(term));
        }
        if (type is not null)
            query = query.Where(item => item.Type == type);
        if (status is not null)
            query = query.Where(item => item.Status == status);
        if (!string.IsNullOrWhiteSpace(industry))
        {
            var industryTerm = industry.Trim().ToLowerInvariant();
            query = query.Where(item => item.Industry != null &&
                item.Industry.ToLower() == industryTerm);
        }

        var customers = await query.OrderBy(item => item.Name).ToListAsync();
        var csv = new StringBuilder();
        csv.AppendLine("CustomerCode,Type,Name,Email,Phone,Industry,Address,BillingAddress,Status,CreatedAt");
        foreach (var item in customers)
        {
            csv.AppendLine(string.Join(',', new[]
            {
                item.Reference,
                item.Type.ToString(),
                item.Name,
                item.Email ?? string.Empty,
                item.Phone ?? string.Empty,
                item.Industry ?? string.Empty,
                item.Address,
                item.BillingAddress ?? string.Empty,
                item.Status.ToString(),
                item.CreatedAt.ToString("O")
            }.Select(EscapeCsv)));
        }

        return File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv",
            $"customers-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    [HttpPost("import")]
    [RequestSizeLimit(MaximumImportBytes)]
    public async Task<ActionResult<CustomerImportResult>> Import(
        [FromForm] IFormFile? file,
        [FromQuery] bool preview = true)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!CustomerApi.TryGetUserId(User, out var userId))
            return Unauthorized();
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Choose a non-empty CSV file." });
        if (file.Length > MaximumImportBytes)
            return BadRequest(new { message = "CSV imports are limited to 2 MB." });
        if (!string.Equals(Path.GetExtension(file.FileName), ".csv", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Only CSV files are supported." });

        string content;
        using (var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, true))
            content = await reader.ReadToEndAsync();

        IReadOnlyList<IReadOnlyList<string>> rows;
        try
        {
            rows = CsvRecords.Parse(content);
        }
        catch (FormatException error)
        {
            return BadRequest(new { message = error.Message });
        }
        if (rows.Count < 2)
            return BadRequest(new { message = "The CSV must include a header and at least one customer row." });
        if (rows.Count - 1 > MaximumImportRows)
            return BadRequest(new { message = $"Imports are limited to {MaximumImportRows} customer rows." });

        var header = rows[0].Select(value => value.Trim().TrimStart('\uFEFF').ToLowerInvariant()).ToList();
        var nameIndex = header.IndexOf("name");
        if (nameIndex < 0)
            return BadRequest(new { message = "The CSV needs a Name column." });
        var existing = await db.Customers.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => new DuplicateKey(item.Name, item.Email, item.Phone))
            .ToListAsync();
        var existingNames = existing.Select(item => Normalize(item.Name)).ToHashSet(StringComparer.Ordinal);
        var existingEmails = existing.Where(item => item.Email is not null)
            .Select(item => Normalize(item.Email!)).ToHashSet(StringComparer.Ordinal);
        var acceptedNames = new HashSet<string>(StringComparer.Ordinal);
        var acceptedEmails = new HashSet<string>(StringComparer.Ordinal);
        var parsed = new List<ImportedCustomer>();
        var results = new List<CustomerImportRow>();

        for (var index = 1; index < rows.Count; index++)
        {
            var fields = rows[index];
            string Value(string key)
            {
                var column = header.IndexOf(key);
                return column >= 0 && column < fields.Count ? fields[column].Trim() : string.Empty;
            }

            var name = fields.Count > nameIndex ? fields[nameIndex].Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            {
                results.Add(new CustomerImportRow(index + 1, name, false, "Name is required and must be 200 characters or fewer."));
                continue;
            }

            var email = CustomerApi.NormalizeOptional(Value("email"))?.ToLowerInvariant();
            if (email is not null && !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            {
                results.Add(new CustomerImportRow(index + 1, name, false, "Email address is invalid."));
                continue;
            }

            var normalizedName = Normalize(name);
            var normalizedEmail = email is null ? null : Normalize(email);
            var duplicate = existingNames.Contains(normalizedName) ||
                acceptedNames.Contains(normalizedName) ||
                (normalizedEmail is not null &&
                    (existingEmails.Contains(normalizedEmail) || acceptedEmails.Contains(normalizedEmail)));
            if (duplicate)
            {
                results.Add(new CustomerImportRow(index + 1, name, false, "Possible duplicate; review the existing customer before importing."));
                continue;
            }

            var typeText = Value("type");
            var customerType = CustomerType.Corporate;
            if (typeText.Length > 0 &&
                (!Enum.TryParse(typeText, true, out customerType) ||
                 !Enum.IsDefined(customerType)))
            {
                results.Add(new CustomerImportRow(index + 1, name, false, "Customer type must be Individual or Corporate."));
                continue;
            }

            var phone = CustomerApi.NormalizeOptional(Value("phone"));
            var industry = CustomerApi.NormalizeOptional(Value("industry"));
            var address = Value("address");
            var billingAddress = CustomerApi.NormalizeOptional(Value("billingaddress"));
            if (phone?.Length > 50 || industry?.Length > 100 ||
                address.Length > 500 || billingAddress?.Length > 500)
            {
                results.Add(new CustomerImportRow(index + 1, name, false, "One or more fields exceed the supported length."));
                continue;
            }

            var customer = new Customer
            {
                OrganizationId = organizationId,
                Reference = CustomerApi.NewReference(),
                Type = customerType,
                Name = name,
                Email = email,
                Phone = phone,
                Industry = industry,
                Address = address,
                BillingAddress = billingAddress
            };
            parsed.Add(new ImportedCustomer(index + 1, customer));
            results.Add(new CustomerImportRow(index + 1, name, true, null));
            existingNames.Add(normalizedName);
            if (normalizedEmail is not null)
                existingEmails.Add(normalizedEmail);
            acceptedNames.Add(normalizedName);
            if (normalizedEmail is not null)
                acceptedEmails.Add(normalizedEmail);
        }

        var validCount = parsed.Count;
        var rejectedCount = results.Count(item => !item.Accepted);
        if (!preview && validCount > 0)
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            db.Customers.AddRange(parsed.Select(item => item.Customer));
            db.CustomerImportJobs.Add(new CustomerImportJob
            {
                OrganizationId = organizationId,
                CreatedByUserId = userId,
                FileName = Path.GetFileName(file.FileName),
                RowCount = rows.Count - 1,
                ImportedCount = validCount,
                RejectedCount = rejectedCount
            });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        else if (!preview)
        {
            db.CustomerImportJobs.Add(new CustomerImportJob
            {
                OrganizationId = organizationId,
                CreatedByUserId = userId,
                FileName = Path.GetFileName(file.FileName),
                RowCount = rows.Count - 1,
                ImportedCount = 0,
                RejectedCount = rejectedCount
            });
            await db.SaveChangesAsync();
        }

        return Ok(new CustomerImportResult(
            preview, rows.Count - 1, preview ? 0 : validCount,
            rejectedCount, results));
    }

    [HttpGet("imports")]
    public async Task<ActionResult<IEnumerable<CustomerImportJob>>> GetImports()
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        return Ok(await db.CustomerImportJobs.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt)
            .Take(50)
            .ToListAsync());
    }

    private static string Normalize(string value) =>
        string.Join(' ', value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant();

    private static string EscapeCsv(string value) =>
        $"\"{value.Replace("\"", "\"\"")}\"";

    private sealed record DuplicateKey(string Name, string? Email, string? Phone);
    private sealed record ImportedCustomer(int Row, Customer Customer);
}

public sealed record CustomerImportRow(int Row, string Name, bool Accepted, string? Message);
public sealed record CustomerImportResult(
    bool IsPreview,
    int TotalRows,
    int ImportedRows,
    int RejectedRows,
    IReadOnlyList<CustomerImportRow> Rows);

internal static class CsvRecords
{
    public static IReadOnlyList<IReadOnlyList<string>> Parse(string content)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];
            if (character == '"')
            {
                if (quoted && index + 1 < content.Length && content[index + 1] == '"')
                {
                    field.Append('"');
                    index++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (!quoted && character == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (!quoted && character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < content.Length && content[index + 1] == '\n')
                    index++;
                row.Add(field.ToString());
                field.Clear();
                if (row.Any(value => value.Length > 0))
                    rows.Add(row);
                row = [];
            }
            else
            {
                field.Append(character);
            }
        }

        if (quoted)
            throw new FormatException("The CSV contains an unclosed quoted field.");
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            if (row.Any(value => value.Length > 0))
                rows.Add(row);
        }
        return rows;
    }
}
