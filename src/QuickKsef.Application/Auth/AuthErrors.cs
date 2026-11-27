using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Auth;

public static class AuthErrors
{
    // The same error for "no such user" and "wrong password", so the response
    // doesn't reveal which emails have an account.
    public static readonly Error InvalidCredentials = new(
        "Auth.InvalidCredentials", "Invalid email or password.", ErrorType.Unauthorized);

    public static readonly Error LockedOut = new(
        "Auth.LockedOut", "Too many failed login attempts. Try again later.", ErrorType.Unauthorized);

    public static readonly Error InvalidRefreshToken = new(
        "Auth.InvalidRefreshToken", "The session has expired. Log in again.", ErrorType.Unauthorized);

    public static readonly Error EmailTaken = new(
        "Auth.EmailTaken", "An account with this email already exists.", ErrorType.Conflict);

    public static Error RegistrationFailed(IReadOnlyDictionary<string, string[]> details) => new(
        "Auth.RegistrationFailed", "The registration data is invalid.", ErrorType.Validation, details);

    public static readonly Error DemoUnavailable = new(
        "Auth.DemoUnavailable",
        "The demo isn't available right now. Try again later, or create your own account.",
        ErrorType.Unavailable);
}
