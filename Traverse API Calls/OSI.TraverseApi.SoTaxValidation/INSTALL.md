# OSI.TraverseApi.SoTaxValidation — Installation Guide

Custom TRAVERSE API plugin exposing a single-order, synchronous Tax Validation/recalculation endpoint.

---

## Build status

**Built.** `install-custom\SoTaxValidation\bin\OSI.TraverseApi.SoTaxValidation.dll` (+ `.pdb`) is
compiled and ready to drop in.

**Important caveat on provenance:** this session had no vanilla TraverseERP-Base API host's `bin\`
available to source `TRAVERSE.Business.SalesOrder.dll` / `TRAVERSE.Business.Tax.dll` /
`TRAVERSE.Business.Transaction.dll` / `Avalara.AvaTax.RestClient.dll` from, so `Core\` was
populated with FoodScience's PPG **R28 (24355)** copies (from `custom-ppg-api-foodscience\Core\`)
as a stand-in — confirmed to be the same underlying TraverseERP framework/classes (ProcessPro is
an overlay, not a fork; see `custom-ppg-api-foodscience\CLAUDE.md`), so this compiles and should
run correctly against any TraverseERP-Base host. However, **before deploying this exact binary to
a non-ProcessPro TraverseERP-Base customer**, re-build against that customer's own host DLLs (same
four assemblies, pulled from their `bin\`) rather than shipping the PPG-compiled artifact as-is —
the `Private=False` references mean the business DLLs themselves aren't bundled, but confirm your
target's assembly versions are compatible first (see the version-skew risk noted for FoodScience's
own host in `custom-ppg-api-foodscience\CLAUDE.md` — the same class of risk applies here).

## Prerequisites

- TRAVERSE REST API host already installed and running in IIS.
- `TRAVERSE.Business.SalesOrder.dll`, `TRAVERSE.Business.Tax.dll`, `TRAVERSE.Business.Transaction.dll`,
  and `Avalara.AvaTax.RestClient.dll` present in the host `\bin\` (standard for any TRAVERSE
  install with tax service configured).
- `Core\` is currently populated with the FoodScience PPG R28 (24355) stand-in copies (see caveat
  above). To rebuild against a different target, copy those four DLLs from that host's `bin\`
  folder into this repo's `Core\` first, matching the exact build/version you're deploying against.
  `TRAVERSE.Business.Transaction.dll` is a transitive dependency — confirmed via a real build of
  the FoodScience counterpart of this plugin (`custom-ppg-api-foodscience`) against the R28/24355
  DLL set: `TransactionHeader` implements `ITransactionHeader`, which lives in that assembly, not
  in `TRAVERSE.Business.SalesOrder` itself; the compiler needs it even though this project never
  references `ITransactionHeader` by name.
- Also confirm `Newtonsoft.Json.dll` / `System.Web.Http.dll` / `System.Net.Http.Formatting.dll`
  versions in the `packages\` restore match what's actually deployed on the target host's
  `bin\ApiPlugins\` — a version mismatch compiles fine but can fail at load time. If in doubt,
  pull those three DLLs from the host directly (as the FoodScience build does) instead of relying
  on NuGet-restored versions.
- A configured tax service (Avalara) for the target company — `Utility.GetEnableTaxCalculation(compId)`
  must return true, or the endpoint throws `FeatureNotSupportedException`.
- A TRAVERSE API user account with a bearer token.

---

## Step 1 — Build the DLL

```powershell
nuget restore "Traverse API Calls\OSI.TraverseApi.Global.sln" -ConfigFile nuget.config
msbuild "Traverse API Calls\OSI.TraverseApi.SoTaxValidation\OSI.TraverseApi.SoTaxValidation.csproj" `
        /p:Configuration=Release /p:Platform=x64
```

Output: `Traverse API Calls\OSI.TraverseApi.SoTaxValidation\bin\x64\Release\OSI.TraverseApi.SoTaxValidation.dll`

If `$(EverstarGlobalAPI)` is set, the post-build event copies the DLL automatically.

---

## Step 2 — Copy DLL to ApiPlugins

```powershell
copy /Y "...\OSI.TraverseApi.SoTaxValidation.dll" "C:\inetpub\wwwroot\bin\ApiPlugins\"
```

---

## Step 3 — Register the function in the TRAVERSE SYS database

Run `install-custom\SoTaxValidation\Register-SoTaxValidation.sql` against **SYS**. It inserts one
row into `dbo.tblSmApiFunctionHeader` — confirmed as the real, *current* table name via
`Traverse API\TraverseApi.Installer\MigrationScript.sql` in this repo (a real, first-party
installer script that migrates API metadata from the OLD bare-named schema, e.g.
`dbo.ApiFunctionHeader` — the table `Server\Sys\PostProcess\ApiFunctionHeader.sql` builds — into
the NEW `tblSm`-prefixed schema during a reinstall). Columns are identical either way; only the
table name changed. This is the same table name FoodScience's SYSFSC database uses — the `tblSm`
prefix is a schema-version difference, not a generic-vs-ProcessPro one:

```sql
IF NOT EXISTS (
    SELECT 1 FROM [dbo].[tblSmApiFunctionHeader] WHERE [ID] = '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D'
)
BEGIN
    INSERT INTO [dbo].[tblSmApiFunctionHeader]
        ([ID], [Name], [AppId], [Type], [Notes], [Scope], [OverrideID], [QueryTableName])
    VALUES
        ('7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D',
         N'SO Tax Validation', N'SO',
         2,      -- Type: Transactions (enum: 1=Setup and Maintenance, 2=Transactions, 3=Other)
         N'Synchronously recalculate tax for a single Sales Order transaction.',
         4,      -- Scope: AllowNew (POST) only — bitmask 1=Read,2=Edit,4=New,8=Delete;
                 -- this endpoint has no GET/PUT/DELETE verb, so no other bit applies
                 -- (matches the real "GL Transaction Write" precedent row: Type=2, Scope=4)
         NULL, NULL);
END
GO
```

**`dbo.tblSmApiFunctionSchema` rows ARE required** — an earlier version of this doc claimed
otherwise, and that was wrong (confirmed via live test on the FoodScience deployment of this same
endpoint). The host's `ApiEntityModel.SerializeObjectField()` emits ONLY response fields that have
a schema row with the Read bit set (`FieldSetting & 1`) for this FunctionID; with zero rows the
endpoint executes fine but returns an empty `[ {} ]` body. `Register-SoTaxValidation.sql` Step 2
inserts the 7 field rows (`TravFieldName` must exactly match the .NET property names on
`TaxValidationResult`, case-sensitive). Recycle the app pool after inserting them.
Note: the existing `PurchaseApproval` plugin has this same latent gap — its responses will be
empty objects until schema rows are registered for its FunctionID too.

**No per-user/per-company grant is scripted here.** Once this row exists, the function becomes
selectable in the Traverse admin UI (System Manager → API Configuration → API Security Settings,
or equivalent) — grant it to users/companies there.

---

## Step 4 — Restart IIS

```powershell
Restart-WebAppPool -Name "TraverseAPI"
```

---

## Step 5 — Verify

```powershell
# Should return 401 (route found, auth required) not 404
Invoke-WebRequest "http://localhost/api/v2/so/taxvalidation/00012345" -Method POST

# With a valid bearer token:
$headers = @{ Authorization = "Bearer <token>"; "Content-Type" = "application/json" }
Invoke-RestMethod "http://localhost/api/v2/so/taxvalidation/00012345?companyid=CPU" `
    -Method POST -Headers $headers -Body '{}'
```

---

## API Reference

### POST `/api/v2/so/taxvalidation/{transId}?companyid={compId}`

Recalculates tax for a single Sales Order transaction by forcing the same tax-calculation path
Order Entry runs on every save (`ProcessYn = true` -> `TransactionHeaderProvider.Update()` ->
`CalculateTotals()` -> `CalculateTaxes()` -> Avalara), then returns the result.

**Request body (optional):**
```json
{ "force": false }
```
| Field | Required | Default | Meaning |
|---|---|---|---|
| `force` | ✗ | `false` | When `true`, recalculates even if the order currently has no taxable line items. |

**Response:**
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

`status` values:

| Status | Meaning |
|---|---|
| `Validated` | Tax service call completed; order is not held. |
| `Held` | Tax service returned messages (e.g. address issues); `hold = true`. |
| `Skipped` | No taxable line items; no tax-service call made. Pass `force: true` to override. |
| `Error` | The recalculation attempt threw; see `message`. |

**Errors:**

| HTTP | Condition |
|---|---|
| `400` | Missing `transId`, or transaction not found |
| `401` | Missing or invalid bearer token |
| `403` | User not authorized for this function/company, or tax calculation not enabled for the company |
| `404` | `transId` not found |

---

## Known behavior — pre-existing tax adjustments (TaxAmtAdj)

If an order already carries a value in `tblSoTransHeader.TaxAmtAdj`, validation preserves it and
the resulting `NetSalesTax = SalesTax + TaxAmtAdj` — i.e. calculated tax **plus** the adjustment
(confirmed live on the FoodScience deployment: a pre-existing 2.18 adjustment doubled a 2.18
Avalara result to Net 4.36). This is base-product behavior (`UpdateTaxAdjustment()` only resets
adjustments on non-taxable orders; the desktop batch screen does the same). Check
`TaxAmtAdj <> 0` orders before bulk validation, and see the FoodScience repo's SoTaxValidation
README for the policy options (reset-before-recalc vs preserve-channel-net) if adjustments are
common in the target environment.

## Design notes / why this bypasses the batch engine

`TRAVERSE.Business.SalesOrder.TaxServiceTransactionValidation` (the class behind the WinForms
"Transaction Tax Validation" batch screen) reduces, per transaction, to exactly the four-line
sequence this controller performs directly: `Load` by `TransId`, set `ProcessYn = true`,
`MarkAsDirty()`, `provider.Update(compId)`. The `ProcessActivityBase` scaffolding around it exists
only to support multi-row batch selection and `BatchId` lock-checking for the interactive UI —
neither applies to a single order recalculated synchronously via API, so this endpoint skips that
layer entirely and calls the same underlying save path Order Entry already exercises.

See the base repo (`TraverseERP-Base-Trav11-Global2\SalesOrder\Entity\TransHeader\TransactionHeader.cs`
and `...\TaxServiceTransactionValidation\TaxServiceTransactionValidation.cs`) for the reference
implementation this mirrors.
