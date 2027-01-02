using CloudVNA.Infrastructure.Admin;
using CloudVNA.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Mvc;

namespace CloudVNA.ApiHost.Pages.Admin;

public sealed class MembersModel(IAdminPortalQuery query, ITenantContextAccessor accessor) : AdminPageModelBase(query, accessor)
{
    public IReadOnlyList<AdminMemberView> Members { get; private set; } = [];

    public AdminMemberView? Selected { get; private set; }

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
                Selected = await Query.FindMemberAsync(context, id.Value);
                return Selected is null ? NotFound() : Page();
            }

            Members = await Query.ListMembersAsync(context);
            return Page();
        }
        catch (AdminPortalAuthorizationException)
        {
            return Forbid();
        }
    }

    public IActionResult OnPostDisableAsync(Guid id)
    {
        var context = CurrentContext;
        if (context is null || !Query.GetCapabilities(context).CanManageMembers)
        {
            return Forbid();
        }

        return NotFound();
    }
}
