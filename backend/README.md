# Soc Case Management Backend

### Authentication
Accounts are provisioned directly in the database; the API does not expose
public account creation. `POST /api/register` requires a pre-provisioned
account's email and password, then returns an authenticator secret and
`otpauth://` provisioning URI. Add it to an authenticator app, then confirm
setup at `POST /api/register/verify` with the account password and current
six-digit code. `POST /api/login` requires that code as well as the password;
unconfirmed accounts cannot log in. Authenticator secrets are protected with
ASP.NET Core Data Protection, and a code cannot be reused.

In Development, the API generates a temporary JWT signing key if none is
configured; tokens from that run will be invalid after restart. Outside
Development, configure `JwtSettings__SigningKey` as a secret environment
variable with at least 32 UTF-8 bytes. The issuer and audience are set in
`appsettings.json`. Persist/share ASP.NET Core Data Protection keys across
restarts and API instances. Apply the database migration with
`dotnet ef database update` before using registration.

### Authorization
Endpoints require an authenticated user by default. Registration, registration
verification, and login are intentionally anonymous so users can obtain a token.
Alert and case operations, plus the SignalR hub, are limited to Analyst,
SecurityEngineer, Manager, and AccountManager roles. Handover report endpoints
are limited to Manager. Assign roles to provisioned users in the database.

### Setup
To setup the C# backend, use the commands below to install the packages of the application.
```
dotnet build
```
This also creates the `bin` and `obj` folders that are needed to run and develop the backend.
