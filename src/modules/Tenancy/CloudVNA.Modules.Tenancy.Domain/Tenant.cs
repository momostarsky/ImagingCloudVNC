namespace CloudVNA.Modules.Tenancy.Domain;

public sealed class Tenant
{
    private Tenant()
    {
    }

    public Tenant(Guid id, string country, string timeZone)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id 不能为空。", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(country))
        {
            throw new ArgumentException("Country 不能为空。", nameof(country));
        }

        if (string.IsNullOrWhiteSpace(timeZone))
        {
            throw new ArgumentException("TimeZone 不能为空。", nameof(timeZone));
        }

        Id = id;
        Status = TenantStatus.Active;
        Country = country;
        TimeZone = timeZone;
    }

    public Guid Id { get; private set; }

    public TenantStatus Status { get; private set; }

    public string Country { get; private set; } = string.Empty;

    public string TimeZone { get; private set; } = string.Empty;
}
