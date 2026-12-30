using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FixPilot.API.Services;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:organization.read")]
[Route("api/organization")]
public sealed class OrganizationSettingsController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet("business-hours")]
    public async Task<ActionResult<IEnumerable<BusinessHourDto>>> GetBusinessHours()
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var hours = await db.BusinessHours.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.DayOfWeek)
            .Select(item => new BusinessHourDto(
                item.DayOfWeek, item.OpensAt, item.ClosesAt, item.IsClosed))
            .ToListAsync();
        return Ok(hours);
    }

    [HttpPut("business-hours")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<ActionResult<IEnumerable<BusinessHourDto>>> UpdateBusinessHours(
        [FromBody] List<BusinessHourInput> input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (input.Count != 7 || input.Any(item => item.DayOfWeek is < 0 or > 6) ||
            input.Select(item => item.DayOfWeek).Distinct().Count() != 7)
            return BadRequest(new { message = "Provide exactly one schedule for each day of the week." });

        foreach (var day in input.Where(item => !item.IsClosed))
        {
            if (!TimeOnly.TryParseExact(day.OpensAt, "HH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var opensAt) ||
                !TimeOnly.TryParseExact(day.ClosesAt, "HH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var closesAt) ||
                closesAt <= opensAt)
                return BadRequest(new { message = "Open and close times must use HH:mm, and closing must be later than opening." });
        }

        var existing = await db.BusinessHours
            .Where(item => item.OrganizationId == organizationId)
            .ToListAsync();
        db.BusinessHours.RemoveRange(existing);
        var hours = input.Select(item => new BusinessHour(
            organizationId, item.DayOfWeek,
            item.IsClosed ? "00:00" : item.OpensAt,
            item.IsClosed ? "00:00" : item.ClosesAt,
            item.IsClosed)).ToArray();
        db.BusinessHours.AddRange(hours);
        await db.SaveChangesAsync();

        return Ok(hours.OrderBy(item => item.DayOfWeek).Select(item =>
            new BusinessHourDto(item.DayOfWeek, item.OpensAt, item.ClosesAt, item.IsClosed)));
    }

    [HttpGet("holidays")]
    public async Task<ActionResult<IEnumerable<HolidayDto>>> GetHolidays()
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var holidays = await db.OrganizationHolidays.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Date)
            .Select(item => new HolidayDto(item.Id, item.Date, item.Name))
            .ToListAsync();
        return Ok(holidays);
    }

    [HttpPost("holidays")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<ActionResult<HolidayDto>> AddHoliday(AddHolidayRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (await db.OrganizationHolidays.AnyAsync(item =>
            item.OrganizationId == organizationId && item.Date == input.Date))
            return Conflict(new { message = "A holiday is already recorded for that date." });

        var holiday = new OrganizationHoliday(organizationId, input.Date, input.Name);
        db.OrganizationHolidays.Add(holiday);
        await db.SaveChangesAsync();
        return Ok(new HolidayDto(holiday.Id, holiday.Date, holiday.Name));
    }

    [HttpDelete("holidays/{id:guid}")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<IActionResult> DeleteHoliday(Guid id)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var holiday = await db.OrganizationHolidays.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (holiday is null)
            return NotFound();

        db.OrganizationHolidays.Remove(holiday);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("categories")]
    public async Task<ActionResult<IEnumerable<ServiceCategoryDto>>> GetCategories()
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var categories = await db.ServiceCategories.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
            .Select(item => new ServiceCategoryDto(
                item.Id, item.Name, item.Description, item.IsActive, item.SortOrder))
            .ToListAsync();
        return Ok(categories);
    }

    [HttpPost("categories")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<ActionResult<ServiceCategoryDto>> CreateCategory(
        CreateServiceCategoryRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var name = input.Name.Trim();
        if (await db.ServiceCategories.AnyAsync(item =>
            item.OrganizationId == organizationId && item.Name.ToLower() == name.ToLower()))
            return Conflict(new { message = "A service category with that name already exists." });

        var category = new ServiceCategory(
            organizationId, name, input.Description ?? "", input.SortOrder);
        db.ServiceCategories.Add(category);
        await db.SaveChangesAsync();
        return Ok(new ServiceCategoryDto(
            category.Id, category.Name, category.Description, category.IsActive, category.SortOrder));
    }

    [HttpPut("categories/{id:guid}")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<ActionResult<ServiceCategoryDto>> UpdateCategory(
        Guid id,
        UpdateServiceCategoryRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var category = await db.ServiceCategories.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (category is null)
            return NotFound();

        var name = input.Name.Trim();
        if (await db.ServiceCategories.AnyAsync(item =>
            item.OrganizationId == organizationId && item.Id != id &&
            item.Name.ToLower() == name.ToLower()))
            return Conflict(new { message = "A service category with that name already exists." });

        category.Update(name, input.Description ?? "", input.IsActive, input.SortOrder);
        await db.SaveChangesAsync();
        return Ok(new ServiceCategoryDto(
            category.Id, category.Name, category.Description, category.IsActive, category.SortOrder));
    }

    [HttpDelete("categories/{id:guid}")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<IActionResult> DeactivateCategory(Guid id)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var category = await db.ServiceCategories.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (category is null)
            return NotFound();

        category.Update(category.Name, category.Description, false, category.SortOrder);
        await db.SaveChangesAsync();
        return NoContent();
    }
}

public sealed record BusinessHourInput(
    int DayOfWeek,
    string OpensAt,
    string ClosesAt,
    bool IsClosed);

public sealed record BusinessHourDto(
    int DayOfWeek, string OpensAt, string ClosesAt, bool IsClosed);

public sealed record AddHolidayRequest(
    DateOnly Date,
    [param: Required, StringLength(200, MinimumLength = 2)] string Name);

public sealed record HolidayDto(Guid Id, DateOnly Date, string Name);

public sealed record CreateServiceCategoryRequest(
    [param: Required, StringLength(100, MinimumLength = 2)] string Name,
    [param: StringLength(500)] string? Description,
    int SortOrder);

public sealed record UpdateServiceCategoryRequest(
    [param: Required, StringLength(100, MinimumLength = 2)] string Name,
    [param: StringLength(500)] string? Description,
    bool IsActive,
    int SortOrder);

public sealed record ServiceCategoryDto(
    Guid Id, string Name, string Description, bool IsActive, int SortOrder);
