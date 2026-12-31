// ============================================================
// MODULE : M1 — Authentication
// LAYER  : Model (MVC: M) — Data Transfer Objects
// PURPOSE: Defines exactly what crosses the API boundary. Using
//          DTOs instead of entities stops password hashes ever
//          being serialised to the client (NFR4 Security).
// ============================================================
using System.ComponentModel.DataAnnotations;

namespace AiInnovationHub.Api.Models.DTOs;

// ---- INCOMING: registration form (M1) ----
// [Required]/[EmailAddress] give server-side validation (NFR5),
// independent of the checks the React form already performs.
public class RegisterRequest
{
    [Required(ErrorMessage = "Full name is required.")]
    // Explicit ErrorMessage: the framework default leaks the C# property
    // name ("The field FullName must be...") which NFR6 asks us to avoid.
    [StringLength(100, MinimumLength = 2,
        ErrorMessage = "Full name must be between 2 and 100 characters.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Please provide a valid email address.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [MinLength(6, ErrorMessage = "Password must be at least 6 characters.")]
    public string Password { get; set; } = string.Empty;

    [RegularExpression(@"^\+?[0-9 ()\-]{6,20}$", ErrorMessage = "Please provide a valid phone number.")]
    public string? Phone { get; set; }   // optional

    public string Role { get; set; } = "Innovator";
}

// ---- INCOMING: login form (M1) ----
public class LoginRequest
{
    [Required] [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

// ---- INCOMING: the second login step ----
public class VerifyCodeRequest
{
    [Required] public string ChallengeToken { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the 6-digit code from your authenticator app.")]
    [RegularExpression(@"^\s*[0-9]{6}\s*$", ErrorMessage = "The code is 6 digits.")]
    public string Code { get; set; } = string.Empty;
}

// ---- OUTGOING: password accepted, second factor still needed ----
// Deliberately contains no session and no account details.
public class TwoFactorChallengeDto
{
    public bool TwoFactorRequired { get; set; } = true;
    public string ChallengeToken { get; set; } = string.Empty;
    public bool SetupRequired { get; set; }
    public string? Secret { get; set; }       // setup only: for typing in by hand
    public string? OtpAuthUri { get; set; }   // setup only: shown as a QR code
}

// ---- OUTGOING: safe view of a user (no credentials) ----
public class UserDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public int ReputationPoints { get; set; }
}

// ---- OUTGOING: successful login/registration ----
public class AuthResponse
{
    // Sent back in the X-CSRF-Token header. The session token is NOT here:
    // it exists only in the HttpOnly cookie.
    public string CsrfToken { get; set; } = string.Empty;
    public UserDto User { get; set; } = new();
}

// ---- OUTGOING: consistent error shape (NFR6) ----
// The React layer reads err.response.data.message.
public class ErrorResponse
{
    public string Message { get; set; } = string.Empty;
    public ErrorResponse(string message) => Message = message;
}
