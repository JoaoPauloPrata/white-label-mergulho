namespace AzuliaWhiteLabel.Domain.Schools;

public enum SchoolStatus
{
    Active,

    /// <summary>Kept with its data, but its members are refused by the API until it is resumed.</summary>
    Paused
}
