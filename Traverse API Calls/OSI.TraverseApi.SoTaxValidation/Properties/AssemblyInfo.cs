using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("OSI.TraverseApi.SoTaxValidation")]
[assembly: AssemblyDescription("TRAVERSE API custom plugin — Sales Order Tax Validation endpoint. " +
    "Exposes POST /api/v2/so/taxvalidation/{transId} to synchronously recalculate tax for a " +
    "single, live Sales Order transaction via the TRAVERSE tax-service (Avalara) integration.")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCulture("")]
[assembly: ComVisible(false)]
[assembly: Guid("d5e6f7a8-b9c4-4d2e-8f3a-1b2c3d4e5f6a")]

// Version is shared with the rest of the plugin suite via ApiAssemblyInfo.cs (linked file).
// Do NOT add AssemblyVersion / AssemblyFileVersion here — they live in ApiAssemblyInfo.cs.
