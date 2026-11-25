namespace QuickKsef.Application.Common;

/// <summary>The logged-in user making the current request.</summary>
public interface ICurrentUser
{
    Guid Id { get; }
}
