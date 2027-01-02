using CloudVNA.Infrastructure.Admin;
using CloudVNA.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Mvc;

namespace CloudVNA.ApiHost.Pages.Admin;

public sealed class CertificatesModel(IAdminPortalQuery query, ITenantContextAccessor accessor) : AdminPageModelBase(query, accessor)
{
    public IReadOnlyList<AdminCertificateView> Certificates { get; private set; } = [];

    public AdminCertificateView? Selected { get; private set; }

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
                Selected = await Query.FindCertificateAsync(context, id.Value);
                return Selected is null ? NotFound() : Page();
            }

            Certificates = await Query.ListCertificatesAsync(context);
            return Page();
        }
        catch (AdminPortalAuthorizationException)
        {
            return Forbid();
        }
    }

    public IActionResult OnPostRevokeAsync(Guid id)
    {
        var context = CurrentContext;
        if (context is null || !Query.GetCapabilities(context).CanRevokeCertificates)
        {
            return Forbid();
        }

        return NotFound();
    }
}
