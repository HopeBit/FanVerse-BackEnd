namespace FanVerse.Domain.Features.Organizations;

public sealed class Organization
{
    public Organization(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("An organization ID is required.", nameof(id));
        }

        Id = id;
    }

    public Guid Id { get; }
}
