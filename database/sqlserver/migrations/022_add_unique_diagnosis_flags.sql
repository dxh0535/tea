-- Adds backend-only unique diagnosis flags for common symptoms and secondary-category tongue images.

IF OBJECT_ID('dbo.CommonSymptoms', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.CommonSymptoms', 'IsUniqueDiagnosis') IS NULL
BEGIN
    ALTER TABLE dbo.CommonSymptoms
    ADD IsUniqueDiagnosis BIT NOT NULL CONSTRAINT DF_CommonSymptoms_IsUniqueDiagnosis DEFAULT 0;
END
GO

IF OBJECT_ID('dbo.SyndromeChildCategories', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.SyndromeChildCategories', 'TongueImageIsUniqueDiagnosis') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeChildCategories
    ADD TongueImageIsUniqueDiagnosis BIT NOT NULL CONSTRAINT DF_SyndromeChildCategories_TongueImageIsUniqueDiagnosis DEFAULT 0;
END
GO
