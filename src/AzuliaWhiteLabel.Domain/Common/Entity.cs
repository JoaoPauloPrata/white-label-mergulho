namespace AzuliaWhiteLabel.Domain.Common;

public abstract class Entity
{
    public Guid Id { get; protected init; }

    public override bool Equals(object? obj)
        => obj is Entity other && other.GetType() == GetType() && other.Id == Id && Id != Guid.Empty;

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}
