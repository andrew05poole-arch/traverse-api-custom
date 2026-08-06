# TRAVERSE API Custom — Install Packages

This folder holds the delivery/installation package for each independent custom TRAVERSE API
plugin in this repo. Each subfolder is self-contained: its own README with install steps, its own
SQL registration script, and (where prebuilt) its own DLL/zip. Plugins are drop-in — copy a DLL
into `bin\ApiPlugins\` and recycle the app pool — and are independent of one another; install any
subset without affecting the others.

| Tier | Folder | Endpoint | Status |
|---|---|---|---|
| 4 | [`PurchaseApproval/`](PurchaseApproval/README.md) | `POST /api/v2/po/approval/{transId}` — approve/decline a PO Request | Packaged (`tier4.zip`) |
| 5 | [`SoTaxValidation/`](SoTaxValidation/README.md) | `POST /api/v2/so/taxvalidation/{transId}` — recalculate tax for one Sales Order | Built (`bin\OSI.TraverseApi.SoTaxValidation.dll`) — compiled against PPG R28 stand-in DLLs, see caveat in folder README |

Source for each plugin lives under `Traverse API Calls/OSI.TraverseApi.<Name>/` at the repo root;
each subfolder's README links back to its specific source project.

## Adding a new tier

1. Build the plugin project under `Traverse API Calls/` (see repo root `CLAUDE.md` for the
   controller pattern).
2. Create `install-custom/<Name>/README.md` following the existing tiers as a template — restate
   prerequisites, the SQL registration script, and copy/verify/uninstall steps.
3. Add a row to the table above.
