using System.ComponentModel.DataAnnotations;

namespace QuickKsef.Infrastructure.VatWhiteList;

public sealed class VatWhiteListOptions
{
    public const string SectionName = "VatWhiteList";

    /// <summary>https://wl-api.mf.gov.pl/ in production, https://wl-test.mf.gov.pl/ for experiments.</summary>
    [Required]
    public Uri BaseAddress { get; set; } = null!;

    /// <summary>
    /// How long a lookup result is reused. The API has a daily request limit per IP address,
    /// shared by all users of this server, so repeated lookups of the same NIP must not hit it.
    /// </summary>
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromHours(12);
}
