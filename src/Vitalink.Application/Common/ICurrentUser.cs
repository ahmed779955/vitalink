namespace Vitalink.Application.Common;

/// <summary>The authenticated caller, resolved from the JWT by the API layer.</summary>
public interface ICurrentUser
{
    int UserId { get; }
    string Role { get; } // "Doctor" | "Patient" | "Caregiver"
    bool IsAuthenticated { get; }
}
