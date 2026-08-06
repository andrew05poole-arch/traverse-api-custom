using Avalara.AvaTax.RestClient;

namespace TRAVERSE.Web.API.SoTaxValidation.Models
{
    /// <summary>
    /// Response body for POST /api/v2/so/taxvalidation/{transId}.
    /// </summary>
    public class TaxValidationResult
    {
        public string TransId { get; set; }

        /// <summary>
        /// "Validated" — tax service call completed and the order is not held.
        /// "Held"      — tax service returned messages (e.g. address issues); order.Hold = true.
        /// "Skipped"   — no taxable line items; no call was made (see Message).
        /// "Error"     — the recalculation attempt threw; see Message.
        /// </summary>
        public string Status { get; set; }

        public string Message { get; set; }

        public bool Hold { get; set; }

        public decimal TaxableSales { get; set; }

        public decimal NonTaxableSales { get; set; }

        /// <summary>
        /// Full Avalara AvaTax transaction result (tax amounts, jurisdictions, messages/errors),
        /// as populated by TRAVERSE.Business.SalesOrder.TransactionHeader.CalculateTaxes().
        /// Null when the tax service was not called (e.g. Status == "Skipped").
        /// </summary>
        public TransactionModel AvaTaxResult { get; set; }
    }
}
