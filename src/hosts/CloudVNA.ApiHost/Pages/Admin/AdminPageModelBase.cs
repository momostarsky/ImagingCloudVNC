using CloudVNA.Infrastructure.Admin;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CloudVNA.ApiHost.Pages.Admin;

public abstract class AdminPageModelBase(IAdminPortalQuery query, ITenantContextAccessor accessor) : PageModel
{
    protected IAdminPortalQuery Query { get; } = query ?? throw new ArgumentNullException(nameof(query));

    protected ITenantContext? CurrentContext => accessor.Current;

    protected IActionResult ForbidWithoutContext() => Forbid();
}
