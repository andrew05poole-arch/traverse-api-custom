# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Solutions

There are two separate solutions:

- **`Traverse API/TraverseAPI.sln`** — the Web API host application (controllers, auth, routing, middleware)
- **`Traverse API Calls/OSI.TraverseApi.Global.sln`** — 30+ domain-specific plugin modules (AccountsReceivable, SalesOrder, Inventory, etc.)

## Build Commands

```powershell
# Restore NuGet packages (main host)
nuget restore "Traverse API/TraverseAPI.sln" -ConfigFile nuget.config

# Build (Release x64 is standard for deployment)
msbuild "Traverse API/TraverseAPI.sln" /p:Configuration=Release /p:Platform=x64

# Same for plugins solution
nuget restore "Traverse API Calls/OSI.TraverseApi.Global.sln" -ConfigFile nuget.config
msbuild "Traverse API Calls/OSI.TraverseApi.Global.sln" /p:Configuration=Release /p:Platform=x64
```

There are no automated tests in the solution.

## Architecture

### Host + Plugin Model

The Web API host (`TraverseAPI`) is the HTTP entry point. It loads plugin assemblies at startup from `bin\ApiPlugins\` via reflection (`OAuthStartup.LoadPluginAssemblies()`). Each plugin DLL contributes its own controllers, which are discovered through standard Web API attribute routing. Dropping a plugin DLL into `bin\ApiPlugins\` and restarting the app is sufficient to expose its endpoints.

**Startup sequence** (`App_Start/OAuthStartup.cs`):
1. Connect to TRAVERSE ERP via `TravConnectionManager.Connect()`
2. Configure OAuth 2.0 (`/api_token` endpoint, 12-hour access tokens, 30-day refresh tokens)
3. Load plugin assemblies from `bin\ApiPlugins\`
4. Register routes, areas, bundles
5. Install global error handler (`ApiErrorHandler`)

### Controller Pattern

All controllers extend `ApiControllerBase` (decorated with `[ApiAuthorize, ApiCorsPolicy]`). Each HTTP method is decorated with `[ApiRoute]`:

```csharp
[ApiRoute("function-guid", 2f, "customer/{id?}", typeof(Customer))]
public IHttpActionResult Get(string id = null) { ... }
```

`ApiRoute` parameters:
- `functionId` — GUID registered in the API database; used for authorization checks
- `revision` — determines URL prefix (`2f` → `/api/v2/`, `1f` → `/api/v1/`)
- `template` — path segment appended after the app ID
- `typeForDocumentation` — type used to generate Swagger docs

Final URL format: `/api/v{revision}/{appId}/{template}` (e.g., `/api/v2/pc/customer/{id}`)

Base class provides: `CompId`, `PageNumber`, `PageSize` from the OWIN context; `Ok(object)` that builds a paginated `ApiOkResult`; `FilterEntityList()` / `ValidateEntity()` for security filtering and business-rule validation.

### Authorization Model

`ApiAuthorizeAttribute` enforces:
- Valid OAuth bearer token
- User's `ApiUserFunctionComp` record for the function GUID must exist and be active
- Method-level flags: `AllowRead` (GET), `AllowEdit` (PUT), `AllowNew` (POST), `AllowDelete` (DELETE)
- Company access — the `?company=` query param is validated against the user's permitted companies

### Response Serialization

`ApiEntityModel` (a `DynamicObject` / `IDictionary<string, object>`) mediates between TRAVERSE entity classes and the JSON response. Controllers override `AddPropertyDelegates()` to register field-level transformations. JSON output uses camelCase (`CamelCasePropertyNamesContractResolver`). Pagination metadata is returned in the response envelope from `ApiOkResult`.

### Error Mapping

`ApiErrorHandler` maps exceptions to HTTP status codes:
- `InvalidValueException` → 400
- `PermissionDeniedException` → 401
- `BusinessRuleException` → 403
- `ApiRouteNotFoundException` → 404
- `EntityValidationException`, `PeriodClosedException` → 409

### Configuration

Read from `Web.config` appSettings and the linked `ApiConnectionInfo.config`:

| Key | Purpose |
|-----|---------|
| `TraverseSysDB` | TRAVERSE system database (also used as `ApiDatabase`) |
| `DfltCompanyDB` | Default company database |
| `TravLicenseServer` / `TravLicensePort` | License server |
| `ApiTravUsername` / `ApiTravPassword` | TRAVERSE service account (password is encrypted) |
| `TravCommandTimeout` | SQL command timeout in seconds (default: 30) |
| `TokenEndpoint` | OAuth token path (default: `/api_token`) |
| `CorsOrigins` | Comma-separated allowed CORS origins |

## Key Files

| File | Purpose |
|------|---------|
| `Traverse API/TraverseAPI/App_Start/OAuthStartup.cs` | OWIN startup, plugin loading, OAuth config |
| `Traverse API/TraverseAPI/App_Start/TravApiConfig.cs` | Typed access to all `Web.config` settings |
| `Traverse API/TraverseAPI/Controllers/ApiControllerBase.cs` | Base class for all API controllers |
| `Traverse API/TraverseAPI/Attributes/ApiRouteAttribute.cs` | Custom route + authorization attribute |
| `Traverse API/TraverseAPI/Attributes/ApiAuthorizeAttribute.cs` | Request authorization filter |
| `Traverse API/TraverseAPI/Providers/TravConnectionManager.cs` | Singleton TRAVERSE connection |
| `Traverse API/TraverseAPI/Handlers/ApiErrorHandler.cs` | Global exception → HTTP status mapping |
| `Traverse API/TraverseAPI/Models/ApiEntityModel.cs` | Dynamic response serialization model |
| `Traverse API Calls/OSI.TraverseAPI.Business/` | Shared entity classes used across all plugins |

## Adding a New Endpoint

1. Choose the appropriate plugin project under `Traverse API Calls/` (or create one if the module doesn't exist).
2. Create a controller extending `ApiControllerBase`.
3. Declare a `const string FunctionID` (GUID that must be registered in the API database).
4. Add action methods decorated with `[ApiRoute(FunctionID, 2f, "route/{id?}", typeof(EntityType))]`.
5. Implement `AddPropertyDelegates()` (can be empty `{ }` if no custom serialization is needed).
6. Build and copy the DLL to `bin\ApiPlugins\`, then restart IIS.
