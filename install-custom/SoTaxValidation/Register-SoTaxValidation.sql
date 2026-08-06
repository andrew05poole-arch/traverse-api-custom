-- Register the "SO Tax Validation" custom function in TRAVERSE's System Manager database (SYS),
-- so it becomes a selectable, grantable function in the Traverse admin UI.
--
-- Table: dbo.tblSmApiFunctionHeader
--   Confirmed via C:\_Git\traverse-api-custom\Traverse API\TraverseApi.Installer\MigrationScript.sql
--   — a real, first-party TRAVERSE installer script that migrates API metadata from the OLD schema
--   (bare names: dbo.ApiFunctionHeader, dbo.ApiUser, dbo.ApiUserFunction, ...) into the NEW schema
--   (dbo.tblSmApiFunctionHeader, dbo.tblSmApiUser, dbo.tblSmApiUserFunction, ...) during a reinstall.
--   Columns are identical either way — see
--   C:\_Git\traverse-api-custom\Server\Sys\PostProcess\ApiFunctionHeader.sql for the column
--   definitions (that script builds the OLD bare-named table; the live/current SYS database on
--   any TRAVERSE install that has gone through an API reinstall — which the vendor's own install
--   docs say is mandatory, not optional — will have the NEW tblSm-prefixed table instead).
--   This is the same table name FoodScience's SYSFSC database uses (confirmed via SSMS) — the
--   "tblSm" prefix is a schema-version difference, not a generic-vs-ProcessPro difference.
--
-- Columns:
--   ID              uniqueidentifier, PK  -- the FunctionID; must match the controller's
--                                             ApiSoTaxValidationController.FunctionID constant
--   Name            nvarchar(50)          -- human-readable label shown in the admin UI
--                                             (this is NOT the URL route — the route comes from
--                                             the [ApiRoute] attribute in the controller's C# code)
--   AppId           nvarchar(4)           -- module grouping code
--   Type            tinyint               -- enum: 1=Setup and Maintenance, 2=Transactions, 3=Other
--   Notes           nvarchar(max)         -- free-text description
--   Scope           tinyint               -- bitmask: 1=AllowRead(GET), 2=AllowEdit(PUT),
--                                             4=AllowNew(POST), 8=AllowDelete(DELETE).
--                                             Declares which access types are even meaningful for
--                                             this function — the admin UI uses this to know which
--                                             permission checkboxes to offer when granting a user
--                                             access. This endpoint is POST-only, so Scope = 4
--                                             (matches the real "GL Transaction Write" precedent
--                                             row: Type=2, Scope=4).
--   OverrideID      uniqueidentifier      -- NULL — not replacing/overriding an existing function
--   QueryTableName  nvarchar(max)         -- NULL — only used by dynamic/metadata-driven endpoints
--                                             that have no C# controller (e.g. a raw SQL-backed
--                                             "view" function); this is a real code-based
--                                             controller, so it's not used here.
--
-- dbo.tblSmApiFunctionSchema rows ARE required (Step 2 below) — CONFIRMED VIA LIVE TEST on the
-- FoodScience deployment of this same endpoint: ApiEntityModel.SerializeObjectField() emits ONLY
-- fields that have a schema row with the Read bit set (FieldSetting & 1) for this FunctionID.
-- With zero schema rows the endpoint authenticates and executes fine but returns "[ {} ]" — an
-- empty object. TravFieldName must EXACTLY match the .NET property name on the response model
-- (case-sensitive lookup); ApiFieldName is the JSON key on the wire.
--
-- No per-user/per-company grant is scripted here — grant access to this function via the
-- Traverse admin UI once this row exists and the function is selectable there.

IF NOT EXISTS (
    SELECT 1 FROM [dbo].[tblSmApiFunctionHeader] WHERE [ID] = '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D'
)
BEGIN
    INSERT INTO [dbo].[tblSmApiFunctionHeader]
        ([ID], [Name], [AppId], [Type], [Notes], [Scope], [OverrideID], [QueryTableName])
    VALUES
        ('7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D',
         N'SO Tax Validation',
         N'SO',
         2,      -- Type: Transactions
         N'Synchronously recalculate tax for a single Sales Order transaction. POST /api/v2/so/taxvalidation/{transId}',
         4,      -- Scope: AllowNew (POST) only
         NULL,   -- OverrideID
         NULL);  -- QueryTableName
    PRINT 'Registered tblSmApiFunctionHeader for SO Tax Validation';
END
ELSE
    PRINT 'tblSmApiFunctionHeader entry already exists — skipped';
GO

-- ── Step 2: response field schema (required — see header) ──────────────────────────────
-- ID is identity — deliberately omitted. FieldSetting = 1 (Read: response output only;
-- the request body's optional "force" flag is read directly by the controller and does
-- not need a schema row).
IF NOT EXISTS (
    SELECT 1 FROM [dbo].[tblSmApiFunctionSchema]
    WHERE [FunctionID] = '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D'
)
BEGIN
    INSERT INTO [dbo].[tblSmApiFunctionSchema]
        ([SeqNum], [FunctionID], [TravFieldName], [ApiFieldName], [ValueTranslation], [Notes], [FieldSetting], [ChildFunctionID], [QueryColumnName])
    VALUES
        (10, '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D', N'TransId',         N'transId',         NULL, NULL, 1, NULL, NULL),
        (20, '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D', N'Status',          N'status',          NULL, NULL, 1, NULL, NULL),
        (30, '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D', N'Message',         N'message',         NULL, NULL, 1, NULL, NULL),
        (40, '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D', N'Hold',            N'hold',            NULL, NULL, 1, NULL, NULL),
        (50, '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D', N'TaxableSales',    N'taxableSales',    NULL, NULL, 1, NULL, NULL),
        (60, '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D', N'NonTaxableSales', N'nonTaxableSales', NULL, NULL, 1, NULL, NULL),
        (70, '7B2E9A1C-4F3D-4A8B-9C1E-2D5F6A7B8C9D', N'AvaTaxResult',    N'avaTaxResult',    NULL, NULL, 1, NULL, NULL);
    PRINT 'Registered 7 tblSmApiFunctionSchema rows for SO Tax Validation';
END
ELSE
    PRINT 'tblSmApiFunctionSchema rows already exist — skipped';
GO
