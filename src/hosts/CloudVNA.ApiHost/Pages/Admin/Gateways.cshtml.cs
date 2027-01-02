using CloudVNA.Infrastructure.Admin;
using CloudVNA.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Mvc;

namespace CloudVNA.ApiHost.Pages.Admin;

public sealed class GatewaysModel(IAdminPortalQuery query, ITenantContextAccessor accessor) : AdminPageModelBase(query, accessor)
{
    public IReadOnlyList<AdminGatewayView> Gateways { get; private set; } = [];

    public AdminGatewayView? Selected { get; private set; }

    public AdminPortalCapabilities Capabilities { get; private set; } = new(false, false, false, false);

    public async Task<IActionResult> OnGetAsync(Guid? id = null)
    {
        var context = CurrentContext;
        if (context is null)
        {
            return ForbidWithoutContext();
        }

        try
        {
            Capabilities = Query.GetCapabilities(context);
            if (id.HasValue)
            {
                Selected = await Query.FindGatewayAsync(context, id.Value);
                return Selected is null ? NotFound() : Page();
            }

            Gateways = await Query.ListGatewaysAsync(context);
            return Page();
        }
        catch (AdminPortalAuthorizationException)
        {
            return Forbid();
        }
    }

    public IActionResult OnPostPauseAsync(Guid id)
    {
        var context = CurrentContext;
        if (context is null || !Query.GetCapabilities(context).CanManageGateways)
        {
            return Forbid();
        }

        return NotFound();
    }
}
