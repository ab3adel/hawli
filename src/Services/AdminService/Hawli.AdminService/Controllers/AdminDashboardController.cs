using Hawli.AdminService.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.AdminService.Controllers;

[ApiController]
[Route("api/admin/dashboard")]
[Authorize(Roles = "Admin")]
public sealed class AdminDashboardController : ControllerBase
{
    private readonly DashboardService _dashboard;

    public AdminDashboardController(DashboardService dashboard)
    {
        _dashboard = dashboard;
    }

    [HttpGet]
    public async Task<IActionResult> GetDashboard([FromQuery] int days = 30, CancellationToken cancellationToken = default)
    {
        var dto = await _dashboard.GetDashboardAsync(days, cancellationToken);
        return Ok(dto);
    }
}
