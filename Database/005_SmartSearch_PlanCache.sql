/* =====================================================================
   EHR Smart Search - plan cache (SQL Server 2019+, any version)

   Run this on ONE shared database (the one that holds your Smart Search
   configuration), not in every tenant database. The cache is shared by all
   tenants because it holds no tenant data: only the masked question
   ("transactions for {}") and the plan with its values replaced by placeholders.

   Embeddings are stored as float32 bytes (varbinary). The search runs in memory
   inside each app instance (see SqlServerPlanCacheStore), so no special SQL Server
   feature is needed. On SQL Server 2025 you can move to its native vector type later;
   only the store class changes.
   ===================================================================== */

IF SCHEMA_ID('ss') IS NULL EXEC('CREATE SCHEMA ss AUTHORIZATION dbo');
GO

IF OBJECT_ID('ss.PlanCache') IS NULL
BEGIN
    CREATE TABLE ss.PlanCache
    (
        Id               bigint         NOT NULL IDENTITY(1,1) CONSTRAINT PK_PlanCache PRIMARY KEY,
        MaskedText       nvarchar(400)  NOT NULL,                 -- e.g. "transactions for {}"
        TextHash         char(64)       NOT NULL,                 -- SHA-256 (hex) of MaskedText: exact match without an embedding call
        Embedding        varbinary(max) NOT NULL,                 -- float32 vector of MaskedText
        Dimensions       int            NOT NULL,
        TemplateJson     nvarchar(max)  NOT NULL,                 -- plan with { "$param": n } placeholders, never real values
        RegistryVersion  int            NOT NULL,                 -- PlanVocabulary.Fingerprint(registry): plans of another tool set are ignored
        ValueCount       int            NOT NULL,                 -- number of {} in MaskedText
        HitCount         int            NOT NULL CONSTRAINT DF_PlanCache_HitCount DEFAULT (0),
        RejectCount      int            NOT NULL CONSTRAINT DF_PlanCache_RejectCount DEFAULT (0),
        IsDisabled       bit            NOT NULL CONSTRAINT DF_PlanCache_IsDisabled DEFAULT (0),
        CreatedUtc       datetime2(0)   NOT NULL CONSTRAINT DF_PlanCache_CreatedUtc DEFAULT (SYSUTCDATETIME()),
        LastHitUtc       datetime2(0)   NULL
    );

    CREATE UNIQUE INDEX UX_PlanCache_Text ON ss.PlanCache (TextHash, RegistryVersion);
END
GO

/* Housekeeping (run now and then, e.g. weekly):
   -- entries made for an older tool set can never match again
   DELETE FROM ss.PlanCache WHERE RegistryVersion <> @CurrentRegistryVersion;
   -- entries nobody uses
   DELETE FROM ss.PlanCache WHERE HitCount = 0 AND CreatedUtc < DATEADD(DAY, -60, SYSUTCDATETIME());
*/
