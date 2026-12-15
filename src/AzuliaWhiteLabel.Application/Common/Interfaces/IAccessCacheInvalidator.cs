namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// Drops cached access data (tenant membership, user access) after a command changes who reaches what, so a
/// paused school or a removed member is refused on the next request instead of after the cache expires.
/// </summary>
public interface IAccessCacheInvalidator
{
    void Invalidate();
}
