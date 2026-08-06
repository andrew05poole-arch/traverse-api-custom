# TRAVERSE API Custom — Tier 5: SO Tax Validation

> **DLL:** `OSI.TraverseApi.SoTaxValidation.dll` — **built, in `bin\` alongside this README**
> **Adds:** `POST /api/v2/so/taxvalidation/{transId}` — synchronously recalculate tax for a single
> Sales Order transaction via the TRAVERSE tax-service (Avalara) integration

This is a drop-in TRAVERSE API plugin. Run the database script, copy the DLL, recycle the app
pool — done.

**Build provenance:** compiled 2026-08-05 against reference DLLs from the **PPG24355_R28**
package (TRAVERSE ProcessPro Global 11.2, build **11.2.24355.0**) as a stand-in — no vanilla
TraverseERP-Base API host `bin\` was available to source `TRAVERSE.Business.SalesOrder/Tax/
Transaction.dll` and `Avalara.AvaTax.RestClient.dll` from. Plugin suite version `11.2.26030.0`
(via the shared `ApiAssemblyInfo.cs`). The identical controller design is **verified live** on
FoodScience's R28 API host (see the `custom-ppg-api-foodscience` repo). ProcessPro/PPG is the
same underlying TraverseERP framework (not a fork), so this should run correctly against any
TraverseERP-Base host **whose business tier is a matching build generation** — before deploying
to any customer, rebuild against that customer's own host DLLs and confirm compatibility; a
same-version-number label does NOT guarantee identical binaries (proven byte-level during the
FoodScience deployment). See `Traverse API Calls\OSI.TraverseApi.SoTaxValidation\INSTALL.md`.

---

## What it does

| Endpoint | Description |
|---|---|
| `POST /api/v2/so/taxvalidation/{transId}?companyid={compId}` | Recalculates tax for one Sales Order transaction and returns the result |

Forces the same tax-calculation path Order Entry already runs on every save
(`ProcessYn = true` → save → `CalculateTotals()` → `CalculateTaxes()` → Avalara), directly against
a single live/unposted transaction — no batch job or WinForms "Transaction Tax Validation" screen
involved. See `Traverse API Calls\OSI.TraverseApi.SoTaxValidation\INSTALL.md` for full design notes.

---

## Prerequisites

| Requirement | Detail |
|---|---|
| TRAVERSE REST API | Installed and running in IIS |
| Tax service configured | Avalara (or equivalent) enabled for the target company — `Utility.GetEnableTaxCalculation` must return true |
| SQL Server access | `db_owner` on the **SYS** database for the registration script |
| TRAVERSE API bearer token | Service account recommended for automated calls |
| Build-time DLLs | `TRAVERSE.Business.SalesOrder.dll`, `TRAVERSE.Business.Tax.dll`, `TRAVERSE.Business.Transaction.dll`, `Avalara.AvaTax.RestClient.dll` from the target host's `bin\`, copied into this repo's `Core\` folder before building |

---

## Step 0 — Build the DLL

Already built for this session — see the provenance caveat above. To rebuild against a different
target's DLLs:

```powershell
nuget restore "Traverse API Calls\OSI.TraverseApi.Global.sln" -ConfigFile nuget.config
msbuild "Traverse API Calls\OSI.TraverseApi.SoTaxValidation\OSI.TraverseApi.SoTaxValidation.csproj" `
        /p:Configuration=Release /p:Platform=x64
```

---

## Step 1 — Register the Function in the SYS Database

Run **`Register-SoTaxValidation.sql`** (in this folder) against the **SYS** database.

```powershell
sqlcmd -S localhost\GLOBAL -d SYS -i Register-SoTaxValidation.sql
```

Inserts one row into `dbo.tblSmApiFunctionHeader` (the current schema's table name — see
`INSTALL.md` for why this isn't the older bare `dbo.ApiFunctionHeader`) **plus 7 response-field
rows into `dbo.tblSmApiFunctionSchema`** — no placeholders to edit, and idempotent (safe to
re-run). The schema rows are **required**: the host's response serializer emits only fields that
have a schema row with the Read bit set for this FunctionID — confirmed via live test (empty
`[ {} ]` body until the rows were added). No per-user/company grant is scripted — once the
function row exists it becomes selectable in the Traverse admin UI; grant it there rather than
via SQL.

---

## Step 2 — Copy the DLL to ApiPlugins

```powershell
Copy-Item "Traverse API Calls\OSI.TraverseApi.SoTaxValidation\bin\x64\Release\OSI.TraverseApi.SoTaxValidation.dll" `
          "C:\inetpub\wwwroot\{your-site}\bin\ApiPlugins\" -Force
```

---

## Step 3 — Recycle the App Pool

```powershell
Restart-WebAppPool -Name "TraverseAPI"
```

---

## Step 4 — Verify

```powershell
# Should return 401 (route is live, auth required) — NOT 404
Invoke-WebRequest "http://localhost/api/v2/so/taxvalidation/00012345?companyid=CPU" -Method POST

# With a bearer token:
$headers = @{ Authorization = "Bearer YOUR_TOKEN_HERE"; "Content-Type" = "application/json" }
Invoke-RestMethod "http://localhost/api/v2/so/taxvalidation/00012345?companyid=CPU" `
    -Method POST -Headers $headers -Body '{}'
```

---

## Request / Response Reference

### POST body (optional)

```json
{ "force": false }
```

| Field | Required | Values |
|---|---|---|
| `force` | ✗ | `true`/`false` — recalculate even if the order has no taxable line items (default `false`) |

### Response

```json
{
  "total": 1,
  "data": [{
    "transId": "00012345",
    "status": "Validated",
    "message": null,
    "hold": false,
    "taxableSales": 1250.00,
    "nonTaxableSales": 0.00,
    "avaTaxResult": { "...": "full Avalara TransactionModel" }
  }]
}
```

### Status codes

| Status (body) | Meaning |
|---|---|
| `Validated` | Tax service call completed; order not held |
| `Held` | Tax service returned messages; order placed on Hold |
| `Skipped` | No taxable line items; pass `force: true` to override |
| `Error` | Recalculation attempt threw; see `message` |

### HTTP errors

| HTTP | Cause |
|---|---|
| `400` | Missing/invalid `transId` |
| `401` | Missing or invalid bearer token |
| `403` | API user not authorized for this function/company, or tax calculation not enabled |
| `404` | `transId` not found |

---

## Troubleshooting

| Symptom | Check |
|---|---|
| `404` on the route | DLL not in `ApiPlugins\`, or app pool not recycled |
| `403 Forbidden` | Confirm the calling user has been granted this function (Name: "SO Tax Validation", AppId: "SO") in the Traverse admin UI, for the correct company |
| `403 — Tax calculation is not enabled` | Configure a tax service (Avalara) for the company first |
| DLL loads but route not found | Confirm `FunctionID` in Step 1 SQL matches the controller: `7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D` |
| Build fails — missing `TRAVERSE.Business.SalesOrder`/`TRAVERSE.Business.Tax`/`TRAVERSE.Business.Transaction`/`Avalara.AvaTax.RestClient` | Copy those DLLs from the target host's `bin\` into this repo's `Core\` folder first |

---

## Uninstalling

1. Delete `OSI.TraverseApi.SoTaxValidation.dll` from `bin\ApiPlugins\`
2. Recycle the app pool — the route returns `404` immediately
3. (Optional) Remove the row inserted in Step 1 from `dbo.tblSmApiFunctionHeader`, and revoke the
   function from any users it was granted to in the admin UI

---

## Source

Plugin source: `Traverse API Calls/OSI.TraverseApi.SoTaxValidation/`
