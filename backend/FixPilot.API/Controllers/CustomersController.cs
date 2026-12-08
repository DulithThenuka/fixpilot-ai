using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Roles = "Admin,Owner,Manager")]
[Route("api/customers")]
public sealed class CustomersController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<CustomerDto>>> Get()
    {
        var organizationId = GetOrganizationId();
        var items = await db.Customers.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name)
            .ToListAsync();
        return Ok(items.Select(item => new CustomerDto(
            item.Id, item.Name, item.Email, item.Phone, item.Address)));
    }

    [HttpPost]
    public async Task<ActionResult<CustomerDto>> Create(CreateCustomerRequest input)
    {
        var organizationId = GetOrganizationId();
        var customer = new Customer
        {
            OrganizationId = organizationId,
            Name = input.Name.Trim(),
            Email = input.Email.Trim(),
            Phone = input.Phone.Trim(),
            Address = input.Address.Trim()
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return Ok(new CustomerDto(customer.Id, customer.Name, customer.Email,
            customer.Phone, customer.Address));
    }

    private Guid GetOrganizationId() =>
        Guid.Parse(User.FindFirst("organization_id")?.Value ??
            throw new InvalidOperationException("Organization claim is missing."));
}

public sealed record CreateCustomerRequest(string Name, string Email, string Phone, string Address);
public sealed record CustomerDto(Guid Id, string Name, string Email, string Phone, string Address);
