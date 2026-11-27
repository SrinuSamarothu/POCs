# ASP.NET Core Identity with JWT and Refresh Tokens

## Overview

This project implements authentication and authorization using ASP.NET Core Identity, JWT (JSON Web Tokens), and Refresh Tokens.

ASP.NET Core Identity is responsible for managing users, passwords, roles, and other user-related information. JWT is used to authenticate API requests, while refresh tokens allow users to obtain new access tokens without logging in again whenever an access token expires.

The implementation uses:

- ASP.NET Core Web API
- ASP.NET Core Identity
- Entity Framework Core
- SQL Server
- JWT Authentication
- Refresh Token Rotation

## 1. How the authentication works

The authentication process is divided into two parts:

**Access Token**

An access token is generated when a user successfully logs in. It is a JWT containing information about the authenticated user, such as user ID, email, and assigned roles.

The frontend sends this token with every request to a protected API.

**Refresh Token**

A refresh token is generated along with the access token. Unlike an access token, it is a randomly generated secure string rather than a JWT.

When the access token expires, the frontend uses the refresh token to request a new access token without asking the user to log in again.

Refresh tokens are rotated whenever they are used. The old refresh token is revoked, and a new one is generated.

## 2. Authentication Architecture

The overall authentication flow looks like this:

```text
                    Angular Application
                            |
                            |
                     Login Request
                     Email + Password
                            |
                            v
                  ASP.NET Core Web API
                            |
                            v
                  ASP.NET Core Identity
                            |
                  Validate User Credentials
                            |
                            v
                    Token Generation
                            |
                  +---------+---------+
                  |                   |
                  v                   v
              JWT Token          Refresh Token
             (30 Minutes)          (7 Days)
                  |                   |
                  |                   v
                  |             HttpOnly Cookie
                  |                   |
                  |                   v
                  |              Angular
                  |
                  v
           Protected API Requests
                  |
                  v
          JWT Authentication
                  |
                  v
          Authorization Checks
                  |
                  v
             API Response
```

When the access token expires:

```text
Angular Application
        |
        | Access Token Expired
        |
        v
POST /api/auth/refresh
        |
        | Refresh Token Cookie
        |
        v
ASP.NET Core Web API
        |
        v
Validate Refresh Token
        |
        v
Check Database Record
        |
        v
Revoke Existing Refresh Token
        |
        v
Generate New Access Token
        |
        v
Generate New Refresh Token
        |
        v
Return New Access Token
and Set New Refresh Token Cookie
```

## 3. ASP.NET Core Identity Configuration

ASP.NET Core Identity provides the functionality required to manage application users and their credentials.

Instead of implementing password hashing, user validation, role management, and other authentication-related functionality manually, Identity provides ready-to-use services.

The main Identity services used in this implementation are:

| Service | Responsibility |
|---|---|
| UserManager | Create, update, delete, and manage users |
| SignInManager | Validate user credentials and manage sign-in |
| RoleManager | Create and manage application roles |
| PasswordHasher | Hash and verify user passwords |
| IdentityDbContext | Provides database mappings for Identity tables |

### Custom Application User

A custom user class is created by inheriting from `IdentityUser`.

This allows the application to maintain additional user information along with the default Identity properties.

Example:

```csharp
public class ApplicationUser : IdentityUser
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
```

### ApplicationDbContext

The application database context inherits from `IdentityDbContext<ApplicationUser>`.

This provides the necessary database configurations for Identity without requiring manual creation of user, role, and claim tables.

```csharp
public class ApplicationDbContext
    : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }
}
```

## 4. Database Structure

Entity Framework Core manages the Identity database tables through migrations.

The following tables are created by default:

| Table | Description |
|---|---|
| AspNetUsers | Stores application user information |
| AspNetRoles | Stores application roles |
| AspNetUserRoles | Maps users to their assigned roles |
| AspNetUserClaims | Stores claims assigned to users |
| AspNetRoleClaims | Stores claims assigned to roles |
| AspNetUserLogins | Stores external login provider information |
| AspNetUserTokens | Stores Identity-related authentication tokens |

In addition to these tables, a custom `RefreshTokens` table is maintained.

### RefreshTokens Table

This table stores refresh token information for each authenticated session.

| Column | Description |
|---|---|
| Id | Primary key |
| UserId | Reference to the associated user |
| TokenHash | SHA-256 hash of the refresh token |
| CreatedAt | Token creation date |
| ExpiresAt | Token expiration date |
| RevokedAt | Date when the token was revoked |
| ReplacedByTokenHash | Hash of the replacement token |

Refresh tokens are not stored as plain text. Only their SHA-256 hashes are saved in the database.

This prevents someone with database access from directly using the stored values as valid refresh tokens.

## 5. JWT Configuration

JWT settings are maintained in the application configuration.

Example:

```json
{
  "Jwt": {
    "Issuer": "DBStatistics",
    "Audience": "DBStatisticsClient",
    "SecretKey": "YOUR_SECURE_SECRET_KEY",
    "ExpiryMinutes": 30
  }
}
```

The configuration contains:

- Issuer: Identifies the application that generates the token.
- Audience: Identifies the intended token recipient.
- SecretKey: Used to sign and validate JWT tokens.
- ExpiryMinutes: Defines how long an access token remains valid.

The signing key must be sufficiently strong and stored securely outside source control in production.

JWT authentication is configured using `AddJwtBearer()`.

The middleware validates the token signature, issuer, audience, and expiration before allowing access to protected APIs.

## 6. Refresh Token Implementation

Refresh tokens are generated using a cryptographically secure random number generator.

The generated token is returned to the browser through an HttpOnly cookie, while its hash is stored in the database.

The implementation consists of the following components:

### RefreshTokenService

Responsible for:

- Generating cryptographically secure random tokens.
- Hashing refresh tokens using SHA-256.
- Converting token values into a consistent hash representation.

### TokenService

Responsible for generating JWT access tokens.

It includes the user's identity information and assigned roles as claims.

Keeping token generation in a separate service avoids duplicating JWT creation logic across controllers.

### Refresh Token Rotation

Every successful refresh operation generates a new refresh token.

The existing token is revoked, and the replacement token is stored in the database.

For example:

```text
Initial Login:

Access Token  : AT1
Refresh Token : RT1

After Refresh:

Access Token  : AT2
Refresh Token : RT2

Database:

RT1 -> Revoked
RT2 -> Active
```

If an already-revoked token is presented again, the request must be rejected. Production implementations should also detect token reuse and revoke the associated token family or session.

## 7. Authentication API Endpoints

The authentication controller exposes the following endpoints:

| HTTP Method | Endpoint | Description |
|---|---|---|
| POST | /api/auth/register | Registers a new user |
| POST | /api/auth/login | Validates credentials and generates tokens |
| POST | /api/auth/refresh | Validates the refresh token and generates new tokens |
| POST | /api/auth/logout | Revokes the current refresh token |

### Registration

The registration API accepts user details and creates a new account using `UserManager`.

Identity validates the supplied information, applies password policies, hashes the password, and saves the user in the database.

### Login

The login API validates the user's email and password.

After successful authentication:

1. The user's assigned roles are retrieved.
2. A JWT access token is generated.
3. A secure refresh token is generated.
4. The refresh token hash is saved in the database.
5. The original refresh token is sent through an HttpOnly cookie.
6. The access token is returned in the API response.

### Refresh

The refresh API reads the refresh token from the browser cookie.

It verifies the token against the database and checks whether it has expired or been revoked.

If valid, the existing refresh token is revoked and a new access token and refresh token are generated.

The new refresh token replaces the old cookie.

### Logout

The logout API revokes the refresh token associated with the current session and clears the refresh token cookie.

The frontend should also clear its access token.

Note that an already-issued JWT remains valid until expiration unless additional access-token revocation functionality is implemented.

## 8. Role-Based Authorization

ASP.NET Core Identity supports role-based access control.

Roles can be created using `RoleManager` and assigned to users using `UserManager`.

Example application roles:

- Admin
- DBA
- Viewer

To assign a role:

```csharp
await _userManager.AddToRoleAsync(user, "Admin");
```

To protect an API based on roles:

```csharp
[Authorize(Roles = "Admin")]
[HttpGet("users")]
public IActionResult GetUsers()
{
    return Ok();
}
```

To allow access to any authenticated user:

```csharp
[Authorize]
[HttpGet("profile")]
public IActionResult GetProfile()
{
    return Ok();
}
```

Role information is included in JWT claims so that ASP.NET Core authorization can evaluate the user's permissions.

## 9. Angular Integration

The Angular application communicates with the authentication APIs.

During login, the access token is received in the response body, while the browser handles the refresh token cookie.

The access token should be kept in memory where practical.

The refresh token is stored in an HttpOnly cookie, which prevents JavaScript from directly accessing it.

### Automatic Token Refresh

An Angular HTTP interceptor can handle expired access tokens.

The process is:

1. An API request is sent with the current access token.
2. If the API returns 401 because the access token has expired, the interceptor calls the refresh endpoint.
3. The browser automatically sends the refresh token cookie.
4. The API validates the refresh token and generates new tokens.
5. Angular updates the access token.
6. The interceptor retries the original API request.

Multiple simultaneous 401 responses should share a single refresh operation to avoid concurrent refresh requests.

If the refresh request also fails, the application should clear the authenticated state and redirect the user to the login page.

For cookie-based refresh tokens, the Angular application must send requests with `withCredentials: true`.

The API must also configure CORS to allow the specific frontend origin and credentials.

## 10. Security Considerations

The following practices should be followed when using this authentication implementation:

1. Access tokens should have a relatively short expiration time.
2. Refresh tokens should be generated using a cryptographically secure random number generator.
3. Refresh tokens should never be stored as plain text in the database.
4. Refresh tokens should be rotated after every successful refresh.
5. Revoked or expired refresh tokens must not be accepted.
6. Refresh token reuse should be detected and handled by revoking the associated session or token family.
7. Refresh token cookies should use HttpOnly, Secure, and appropriate SameSite settings.
8. CSRF protection should be implemented for cookie-authenticated refresh and logout requests.
9. JWT signing keys must be stored securely and must not be committed to source control.
10. Active refresh tokens should be revoked when a user is disabled or their credentials are changed, according to the application's security policy.
11. Database concurrency should be handled to prevent multiple requests from successfully rotating the same refresh token.
12. Refresh token sessions should be maintained separately for different devices when multi-device authentication is required.

## 11. Database Migration Commands

After configuring Identity and adding the RefreshTokens entity, execute the following Entity Framework Core commands:

```powershell
Add-Migration InitialIdentity

Update-Database
```

If the Identity migration already exists and only the refresh token entity is being added:

```powershell
Add-Migration AddRefreshTokens

Update-Database
```

These commands generate and apply the database schema.

## 12. Final Authentication Flow

The complete implementation follows this sequence:

1. A user registers through the registration API.
2. ASP.NET Core Identity creates the user and securely stores the password hash.
3. The user logs in using their credentials.
4. Identity validates the credentials.
5. The API generates an access token and a refresh token.
6. The refresh token hash is stored in SQL Server.
7. The original refresh token is sent through an HttpOnly cookie.
8. Angular uses the access token to access protected APIs.
9. When the access token expires, Angular calls the refresh endpoint.
10. The API validates the existing refresh token.
11. The old refresh token is revoked and replaced with a new one.
12. Angular receives a new access token and continues making API requests.
13. When the user logs out, the current refresh token is revoked.

## Conclusion

ASP.NET Core Identity handles user management and credential validation, JWT provides stateless authentication for API requests, and refresh tokens maintain authenticated sessions without requiring users to log in repeatedly.

Keeping these responsibilities separate makes the authentication implementation easier to maintain, extend, and secure as the application grows.