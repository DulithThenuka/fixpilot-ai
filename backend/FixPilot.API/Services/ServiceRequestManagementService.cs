using System.Text.RegularExpressions;
using System.Text;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Services;

public sealed class ServiceRequestManagementService(FixPilotDbContext db)
{
    public static string NewReference() =>
        $"SR-{DateTime.UtcNow:yyMMdd}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    public async Task ApplyInitialSlaAsync(
        ServiceRequest request,
        DateTimeOffset? startAt = null,
        CancellationToken cancellationToken = default)
    {
        var policy = await db.ServiceRequestSlaPolicies.SingleOrDefaultAsync(item =>
            item.OrganizationId == request.OrganizationId &&
            item.Priority == request.Priority, cancellationToken);
        if (policy is null)
            throw new InvalidOperationException(
                $"No SLA policy is configured for {request.Priority} requests.");

        var started = startAt ?? request.CreatedAt;
        if (request.FirstRespondedAt is null)
            request.ResponseDueAt = await BusinessTimeCalculator.AddMinutesAsync(
                db, request.OrganizationId, started,
                policy.ResponseMinutes + request.SlaPausedMinutes, cancellationToken);
        if (request.ResolvedAt is null)
            request.ResolutionDueAt = await BusinessTimeCalculator.AddMinutesAsync(
                db, request.OrganizationId, started,
                policy.ResolutionMinutes + request.SlaPausedMinutes, cancellationToken);
    }

    public static class RequestAttachmentValidator
    {
        public const long MaxFileSizeBytes = 8 * 1024 * 1024;

        public static async Task<(byte[]? Content, string? ContentType, string? Error)>
            ReadAndValidateAsync(IFormFile file)
        {
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var allowedTypes = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [".jpg"] = "image/jpeg",
                [".jpeg"] = "image/jpeg",
                [".png"] = "image/png",
                [".pdf"] = "application/pdf",
                [".txt"] = "text/plain",
                [".log"] = "text/plain",
                [".csv"] = "text/csv"
            };
            if (!allowedTypes.TryGetValue(extension, out var contentType))
                return (null, null, "Supported files are JPG, PNG, PDF, TXT, LOG, and CSV.");
            if (!string.Equals(file.ContentType, contentType, StringComparison.OrdinalIgnoreCase) &&
                !(extension == ".csv" && file.ContentType == "application/csv"))
                return (null, null, "The file type does not match its extension.");

            await using var stream = new MemoryStream((int)file.Length);
            await file.CopyToAsync(stream);
            var content = stream.ToArray();
            var validSignature = extension switch
            {
                ".jpg" or ".jpeg" => content.Length >= 3 &&
                    content[0] == 0xff && content[1] == 0xd8 && content[2] == 0xff,
                ".png" => content.Length >= 8 &&
                    content.AsSpan(0, 8).SequenceEqual(
                        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
                ".pdf" => content.AsSpan().StartsWith("%PDF-"u8),
                _ => IsSafeText(content)
            };
            return validSignature
                ? (content, contentType, null)
                : (null, null, "The file contents do not match a supported format.");
        }

        private static bool IsSafeText(byte[] content)
        {
            try
            {
                var text = new UTF8Encoding(false, true).GetString(content);
                return !text.Any(character =>
                    char.IsControl(character) && character is not '\r' and not '\n' and not '\t');
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }
    }

    public async Task<IReadOnlyList<RequestDuplicateSuggestion>> FindDuplicatesAsync(
        ServiceRequest request,
        CancellationToken cancellationToken = default)
    {
        var candidates = await db.ServiceRequests.AsNoTracking()
            .Where(item => item.OrganizationId == request.OrganizationId &&
                item.Id != request.Id &&
                item.CustomerId == request.CustomerId &&
                item.CreatedAt >= request.CreatedAt.AddDays(-3) &&
                item.Status != RequestStatus.Cancelled)
            .OrderByDescending(item => item.CreatedAt)
            .Take(100)
            .Select(item => new RequestDuplicateCandidate(
                item.Id, item.Reference, item.Title, item.Description,
                item.Category, item.CustomerSiteId, item.Status, item.CreatedAt))
            .ToListAsync(cancellationToken);

        return candidates
            .Select(candidate => new RequestDuplicateSuggestion(
                candidate.Id,
                candidate.Reference,
                candidate.Title,
                candidate.Category,
                Similarity(request, candidate),
                candidate.Status.ToString(),
                candidate.CreatedAt))
            .Where(item => item.Similarity >= 0.25)
            .OrderByDescending(item => item.Similarity)
            .ThenByDescending(item => item.CreatedAt)
            .Take(5)
            .ToArray();
    }

    private static double Similarity(ServiceRequest request, RequestDuplicateCandidate candidate)
    {
        var current = Tokenize($"{request.Title} {request.Description}");
        var other = Tokenize($"{candidate.Title} {candidate.Description}");
        if (current.Count == 0 || other.Count == 0)
            return 0;

        var intersection = current.Intersect(other, StringComparer.Ordinal).Count();
        var union = current.Union(other, StringComparer.Ordinal).Count();
        var textScore = union == 0 ? 0 : (double)intersection / union;
        var categoryScore = string.Equals(
            request.Category, candidate.Category, StringComparison.OrdinalIgnoreCase) ? 0.15 : 0;
        var siteScore = request.CustomerSiteId is not null &&
            request.CustomerSiteId == candidate.CustomerSiteId ? 0.1 : 0;
        return Math.Min(1, textScore * 0.75 + categoryScore + siteScore);
    }

    private static HashSet<string> Tokenize(string value) =>
        Regex.Matches(value.ToLowerInvariant(), "[a-z0-9]{3,}")
            .Select(match => match.Value)
            .Where(word => !StopWords.Contains(word))
            .ToHashSet(StringComparer.Ordinal);

    private static readonly HashSet<string> StopWords =
        ["the", "and", "for", "with", "from", "this", "that", "not", "are", "was", "have"];
}

public sealed record RequestDuplicateSuggestion(
    Guid Id,
    string Reference,
    string Title,
    string Category,
    double Similarity,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record RequestAssignmentSuggestion(
    Guid TechnicianId,
    string TechnicianName,
    bool IsAvailable,
    int SkillMatchCount,
    int OpenWorkOrderCount);

internal sealed record RequestDuplicateCandidate(
    Guid Id,
    string Reference,
    string Title,
    string Description,
    string Category,
    Guid? CustomerSiteId,
    RequestStatus Status,
    DateTimeOffset CreatedAt);

public static class BusinessTimeCalculator
{
    public static async Task<DateTimeOffset> AddMinutesAsync(
        FixPilotDbContext db,
        Guid organizationId,
        DateTimeOffset start,
        int businessMinutes,
        CancellationToken cancellationToken = default)
    {
        if (businessMinutes <= 0)
            return start;
        var (zone, hours, holidays) = await GetCalendar(
            db, organizationId, start, cancellationToken);
        var local = TimeZoneInfo.ConvertTime(start, zone).DateTime;
        var remaining = businessMinutes;
        for (var dayIndex = 0; dayIndex < 2000; dayIndex++)
        {
            var date = DateOnly.FromDateTime(local);
            var hoursForDay = hours[local.DayOfWeek];
            if (hoursForDay.IsClosed || holidays.Contains(date))
            {
                local = date.AddDays(1).ToDateTime(TimeOnly.MinValue);
                continue;
            }

            var open = TimeOnly.ParseExact(hoursForDay.OpensAt, "HH:mm");
            var close = TimeOnly.ParseExact(hoursForDay.ClosesAt, "HH:mm");
            var localTime = TimeOnly.FromDateTime(local);
            if (localTime < open)
                local = date.ToDateTime(open);
            else if (localTime >= close)
            {
                local = date.AddDays(1).ToDateTime(TimeOnly.MinValue);
                continue;
            }

            var available = (int)(close.ToTimeSpan() - local.TimeOfDay).TotalMinutes;
            if (remaining <= available)
            {
                local = local.AddMinutes(remaining);
                while (zone.IsInvalidTime(local))
                    local = local.AddMinutes(1);
                return new DateTimeOffset(
                    TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
            }

            remaining -= available;
            local = date.AddDays(1).ToDateTime(TimeOnly.MinValue);
        }

        throw new InvalidOperationException("The business calendar could not resolve the SLA deadline.");
    }

    public static async Task<int> DifferenceInMinutesAsync(
        FixPilotDbContext db,
        Guid organizationId,
        DateTimeOffset start,
        DateTimeOffset end,
        CancellationToken cancellationToken = default)
    {
        if (end <= start)
            return 0;
        var (zone, hours, holidays) = await GetCalendar(
            db, organizationId, start, cancellationToken);
        var localStart = TimeZoneInfo.ConvertTime(start, zone).DateTime;
        var localEnd = TimeZoneInfo.ConvertTime(end, zone).DateTime;
        var total = 0d;
        for (var date = DateOnly.FromDateTime(localStart);
             date <= DateOnly.FromDateTime(localEnd);
             date = date.AddDays(1))
        {
            var hoursForDay = hours[date.DayOfWeek];
            if (hoursForDay.IsClosed || holidays.Contains(date))
                continue;

            var open = date.ToDateTime(TimeOnly.ParseExact(hoursForDay.OpensAt, "HH:mm"));
            var close = date.ToDateTime(TimeOnly.ParseExact(hoursForDay.ClosesAt, "HH:mm"));
            var overlapStart = localStart > open ? localStart : open;
            var overlapEnd = localEnd < close ? localEnd : close;
            if (overlapEnd > overlapStart)
                total += (overlapEnd - overlapStart).TotalMinutes;
        }
        return checked((int)Math.Floor(total));
    }

    private static async Task<BusinessCalendar> GetCalendar(
        FixPilotDbContext db,
        Guid organizationId,
        DateTimeOffset start,
        CancellationToken cancellationToken)
    {
        var timeZoneId = await db.Organizations.AsNoTracking()
            .Where(item => item.Id == organizationId)
            .Select(item => item.TimeZoneId)
            .SingleOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(timeZoneId))
            throw new InvalidOperationException("The organization time zone is not configured.");

        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var hours = await db.BusinessHours.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .ToDictionaryAsync(item => (DayOfWeek)item.DayOfWeek, cancellationToken);
        if (hours.Count != 7)
            throw new InvalidOperationException("Configure business hours for all seven days before creating requests.");

        var localStart = TimeZoneInfo.ConvertTime(start, zone);
        var firstDate = DateOnly.FromDateTime(localStart.DateTime);
        var lastDate = firstDate.AddYears(5);
        var holidays = await db.OrganizationHolidays.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                item.Date >= firstDate && item.Date <= lastDate)
            .Select(item => item.Date)
            .ToHashSetAsync(cancellationToken);
        return new BusinessCalendar(zone, hours, holidays);
    }

    private sealed record BusinessCalendar(
        TimeZoneInfo Zone,
        IReadOnlyDictionary<DayOfWeek, BusinessHour> Hours,
        HashSet<DateOnly> Holidays);
}
