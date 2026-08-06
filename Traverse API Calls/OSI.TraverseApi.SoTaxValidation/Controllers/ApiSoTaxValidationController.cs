#region Using Directives
using System;
using System.Collections.Generic;
using System.Web.Http;
using TRAVERSE.Business;
using TRAVERSE.Business.SalesOrder;
using TRAVERSE.Business.Tax;
using TRAVERSE.Core;
using TRAVERSE.Web.API;
using TRAVERSE.Web.API.SoTaxValidation.Models;
#endregion

namespace TRAVERSE.Web.API.SoTaxValidation.Controllers
{
    /// <summary>
    /// Sales Order Tax Validation endpoint — synchronously recalculates/re-validates tax for a
    /// single, live (online) Sales Order transaction by forcing the same tax-calculation path
    /// TRAVERSE already runs on every Order Entry save, without going through the WinForms
    /// batch "Transaction Tax Validation" screen or its ProcessActivityBase engine.
    ///
    /// Endpoint:
    ///   POST /api/v2/so/taxvalidation/{transId}   — recalculate tax for one order and return the result
    ///
    /// Business layer:
    ///   Mirrors TRAVERSE.Business.SalesOrder.TaxServiceTransactionValidation.ValidateSOTrans(),
    ///   minus the batch/ProcessActivityBase scaffolding:
    ///     1. Load the TransactionHeader by TransId via TransactionHeaderProvider.
    ///     2. Set ProcessYn = true and MarkAsDirty() — this forces
    ///        GetTaxCalculationSource() to route to TaxCalculationSource.External (Avalara)
    ///        instead of the internal rate engine / delayed mode.
    ///     3. Call provider.Update(compId) — TransactionHeaderProvider.UpdateHeader() then runs
    ///        header.CalculateTotals() -> header.CalculateTaxes() -> ITaxEngine2.Calculate(),
    ///        which is the actual Avalara AvaTax call.
    ///     4. Return the resulting AvaTaxResult / Hold / TaxDetails from the reloaded header.
    ///
    /// This is intentionally NOT wired through TaxServiceTransactionValidation /
    /// ProcessActivityBase — that class only adds batch selection, BatchId-lock checking, and
    /// UI progress reporting on top of the exact same four-line Load/set-flag/Update sequence
    /// used here. None of that batch/locking machinery is required (or desired) for a
    /// synchronous, single-order online call.
    ///
    /// Authorization:
    ///   Standard TRAVERSE API bearer token required (via [ApiAuthorize] on ApiControllerBase).
    ///   The FunctionID below must be registered in the TRAVERSE API database before use —
    ///   see INSTALL.md for the SQL script.
    /// </summary>
    public class ApiSoTaxValidationController : ApiControllerBase
    {
        #region Constants
        /// <summary>
        /// Unique function GUID for this endpoint.
        /// Must be registered in the TRAVERSE API database (see INSTALL.md).
        ///
        /// DB registration (see install-custom\SoTaxValidation\Register-SoTaxValidation.sql):
        ///   tblSmApiFunctionHeader — the function record (Scope=4 POST-only, Type=2 Transactions)
        ///   tblSmApiFunctionSchema — 7 response-field rows; REQUIRED, or the response body is an
        ///                            empty object (the host serializer emits only schema'd fields)
        ///   Per-user/company grants — via the Traverse admin UI, not SQL
        /// </summary>
        public const string FunctionID = "7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D";
        #endregion

        #region Web Methods

        // ── POST /api/v2/so/taxvalidation/{id} ────────────────────────────────
        /// <summary>
        /// Recalculates tax for a single Sales Order transaction and returns the result.
        /// Body is optional; reserved for future options (e.g. forcing recalculation of a
        /// held/error'd order — see "force" below).
        ///
        /// Body (optional): { "force": false }
        ///   force — when true, recalculates even if the header currently has no taxable
        ///           line items (default: false — such orders short-circuit with Skipped).
        /// </summary>
        [ApiRoute(FunctionID, 2f, "taxvalidation/{id}", typeof(TaxValidationResult))]
        public IHttpActionResult Add([FromBody] dynamic body, string id)
        {
            // ── 1. Validate inputs ──────────────────────────────────────────────
            if (string.IsNullOrWhiteSpace(id))
                throw new InvalidValueException("Transaction ID is required.");

            bool force = false;
            if (body != null)
            {
                var forceValue = body.force ?? body.Force;
                if (forceValue != null)
                    bool.TryParse(forceValue.ToString(), out force);
            }

            // ── 2. Confirm tax calculation / tax service is enabled for this company ──
            // BusinessRuleException, not FeatureNotSupportedException — ApiErrorHandler.ParseException
            // only maps a fixed list of exception type NAMES to HTTP status codes (see
            // Traverse API\TraverseAPI\Handlers\ApiErrorHandler.cs); anything not in that list
            // (FeatureNotSupportedException included) falls through to a generic 500 with no detail
            // in the response body. BusinessRuleException maps to 403, which is the correct status
            // for "this company isn't configured to use this feature."
            if (!Utility.GetEnableTaxCalculation(CompId))
            {
                throw new BusinessRuleException(
                    "Tax calculation is not enabled for this company. " +
                    "Configure a tax service (e.g. Avalara) before calling this endpoint.");
            }

            // ── 3. Load the header ──────────────────────────────────────────────
            var provider = new TransactionHeaderProvider();
            var filter = new SqlFilterBuilder<TransactionHeaderBase.Columns>();
            filter.AppendEquals(TransactionHeaderBase.Columns.TransId, id);
            provider.Load(CompId, new FilterCriteria(filter.ToString(), string.Empty));

            if (provider.Count == 0)
                throw new InvalidValueException($"Sales Order transaction '{id}' was not found.");

            var header = provider.Items[0];
            var taxable = (ITaxableTransaction)header;

            // ── 4. Short-circuit orders with nothing taxable, unless forced ─────
            if (!force && (taxable.TaxableItems == null || taxable.TaxableItems.Count == 0))
            {
                return Ok(new List<TaxValidationResult>
                {
                    new TaxValidationResult
                    {
                        TransId = id,
                        Status  = "Skipped",
                        Message = "Transaction has no taxable line items. Pass { \"force\": true } to recalculate anyway."
                    }
                });
            }

            // ── 5. Force an external (Avalara) recalculation on save ────────────
            // Same sequence as TaxServiceTransactionValidation.ValidateSOTrans(), without the
            // batch engine / BatchId-lock check — this order isn't part of a batch job.
            header.ProcessYn = true;
            header.MarkAsDirty();

            string status = "Validated";
            string message = null;

            try
            {
                provider.Update(CompId);
            }
            catch (Exception ex)
            {
                // Surface tax-service errors (e.g. address validation failures) as a result
                // rather than a raw 500 — mirrors the batch validator's per-row error capture.
                status = "Error";
                message = ex.Message;
            }

            // ── 6. Build the response from the SAME instance that ran the Update ─
            // Do NOT reload from the DB here: AvaTaxResult is a transient in-memory property
            // populated during CalculateTaxes() and is never persisted — a reloaded instance
            // always has it null (the full Avalara JSON is persisted separately, to
            // tblSmServiceActivity.Response). Confirmed via live test on the FoodScience
            // deployment; the batch validator (ValidateSOTrans) reads Hold/AvaTaxResult from
            // the post-Update instance for exactly this reason.
            if (taxable.AvaTaxResult?.messages != null && status != "Error")
            {
                status = "Held";
                message = "Tax service returned messages — order placed on Hold. See AvaTaxResult for details.";
            }

            return Ok(new List<TaxValidationResult>
            {
                new TaxValidationResult
                {
                    TransId       = id,
                    Status        = status,
                    Message       = message,
                    Hold          = header.Hold,
                    TaxableSales  = taxable.TaxableSales,
                    NonTaxableSales = taxable.NonTaxableSales,
                    AvaTaxResult  = taxable.AvaTaxResult
                }
            });
        }

        #endregion

        #region Helper Methods

        /// <summary>
        /// Required by ApiControllerBase — no custom property delegates needed for this endpoint.
        /// </summary>
        protected override void AddPropertyDelegates() { }

        #endregion
    }
}
