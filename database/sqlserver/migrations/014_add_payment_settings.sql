SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.PaymentSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PaymentSettings (
        Id INT NOT NULL CONSTRAINT PK_PaymentSettings PRIMARY KEY,
        WalletPaymentEnabled BIT NOT NULL CONSTRAINT DF_PaymentSettings_WalletPaymentEnabled DEFAULT 1,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_PaymentSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.PaymentSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.PaymentSettings', 'WalletPaymentEnabled') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentSettings
    ADD WalletPaymentEnabled BIT NOT NULL CONSTRAINT DF_PaymentSettings_WalletPaymentEnabled DEFAULT 1;
END
GO

IF OBJECT_ID('dbo.PaymentSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.PaymentSettings', 'UpdatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentSettings
    ADD UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_PaymentSettings_UpdatedAt DEFAULT SYSUTCDATETIME();
END
GO

IF OBJECT_ID('dbo.PaymentSettings', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.PaymentSettings WHERE Id = 1)
BEGIN
    INSERT INTO dbo.PaymentSettings (Id, WalletPaymentEnabled, UpdatedAt)
    VALUES (1, 1, SYSUTCDATETIME());
END
GO
