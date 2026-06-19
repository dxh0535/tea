SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.AppState', 'U') IS NOT NULL
BEGIN
    DROP TABLE dbo.AppState;
END
GO

IF OBJECT_ID('dbo.Products', 'U') IS NOT NULL AND COL_LENGTH('dbo.Products', 'ProductNumber') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD ProductNumber NVARCHAR(4) NULL;
END
GO

IF OBJECT_ID('dbo.Products', 'U') IS NOT NULL AND (SELECT COUNT_BIG(1) FROM dbo.Products) > 9999
BEGIN
    THROW 51000, N'产品数量超过 9999，无法分配 4 位产品编号。', 1;
END
GO

IF OBJECT_ID('dbo.Products', 'U') IS NOT NULL AND (
    EXISTS (
        SELECT 1
        FROM dbo.Products
        WHERE ProductNumber IS NULL
           OR ProductNumber = N''
           OR ProductNumber NOT LIKE N'[0-9][0-9][0-9][0-9]'
    )
    OR EXISTS (
        SELECT 1
        FROM dbo.Products
        WHERE ProductNumber IS NOT NULL AND ProductNumber <> N''
        GROUP BY ProductNumber
        HAVING COUNT(1) > 1
    )
)
BEGIN
    ;WITH NumberedProducts AS (
        SELECT
            Id,
            RIGHT(N'0000' + CONVERT(NVARCHAR(4), ROW_NUMBER() OVER (ORDER BY SortOrder, CreatedAt, Id)), 4) AS GeneratedProductNumber
        FROM dbo.Products
    )
    UPDATE product
    SET ProductNumber = numbered.GeneratedProductNumber
    FROM dbo.Products product
    INNER JOIN NumberedProducts numbered ON numbered.Id = product.Id;
END
GO

IF OBJECT_ID('dbo.Products', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.Products', 'ProductNumber') IS NOT NULL
   AND EXISTS (
       SELECT 1
       FROM sys.columns
       WHERE object_id = OBJECT_ID(N'dbo.Products')
         AND name = N'ProductNumber'
         AND is_nullable = 1
   )
BEGIN
    ALTER TABLE dbo.Products
    ALTER COLUMN ProductNumber NVARCHAR(4) NOT NULL;
END
GO

IF OBJECT_ID('dbo.Products', 'U') IS NOT NULL
   AND EXISTS (
       SELECT 1
       FROM sys.indexes
       WHERE object_id = OBJECT_ID(N'dbo.Products')
         AND name = N'IX_Products_ProductNumber'
         AND is_unique = 0
   )
BEGIN
    DROP INDEX IX_Products_ProductNumber ON dbo.Products;
END
GO

IF OBJECT_ID('dbo.Products', 'U') IS NOT NULL
   AND NOT EXISTS (
       SELECT 1
       FROM sys.indexes
       WHERE object_id = OBJECT_ID(N'dbo.Products')
         AND name = N'IX_Products_ProductNumber'
   )
BEGIN
    CREATE UNIQUE INDEX IX_Products_ProductNumber ON dbo.Products(ProductNumber);
END
GO

IF OBJECT_ID('dbo.CustomerFeedbacks', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.CustomerFeedbacks', 'CoverImageUrl') IS NOT NULL
BEGIN
    DECLARE @CustomerFeedbackCoverImageUrlConstraint NVARCHAR(128);
    SELECT @CustomerFeedbackCoverImageUrlConstraint = dc.name
    FROM sys.default_constraints dc
    INNER JOIN sys.columns c
        ON c.default_object_id = dc.object_id
    WHERE dc.parent_object_id = OBJECT_ID('dbo.CustomerFeedbacks')
      AND c.name = N'CoverImageUrl';

    IF @CustomerFeedbackCoverImageUrlConstraint IS NOT NULL
    BEGIN
        DECLARE @DropCustomerFeedbackCoverImageUrlConstraintSql NVARCHAR(MAX);
        SET @DropCustomerFeedbackCoverImageUrlConstraintSql = N'ALTER TABLE dbo.CustomerFeedbacks DROP CONSTRAINT ' + QUOTENAME(@CustomerFeedbackCoverImageUrlConstraint);
        EXEC sp_executesql @DropCustomerFeedbackCoverImageUrlConstraintSql;
    END

    ALTER TABLE dbo.CustomerFeedbacks DROP COLUMN CoverImageUrl;
END
GO

IF OBJECT_ID('dbo.CustomerFeedbacks', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.CustomerFeedbacks', 'VideoUrl') IS NOT NULL
BEGIN
    DECLARE @CustomerFeedbackVideoUrlConstraint NVARCHAR(128);
    SELECT @CustomerFeedbackVideoUrlConstraint = dc.name
    FROM sys.default_constraints dc
    INNER JOIN sys.columns c
        ON c.default_object_id = dc.object_id
    WHERE dc.parent_object_id = OBJECT_ID('dbo.CustomerFeedbacks')
      AND c.name = N'VideoUrl';

    IF @CustomerFeedbackVideoUrlConstraint IS NOT NULL
    BEGIN
        DECLARE @DropCustomerFeedbackVideoUrlConstraintSql NVARCHAR(MAX);
        SET @DropCustomerFeedbackVideoUrlConstraintSql = N'ALTER TABLE dbo.CustomerFeedbacks DROP CONSTRAINT ' + QUOTENAME(@CustomerFeedbackVideoUrlConstraint);
        EXEC sp_executesql @DropCustomerFeedbackVideoUrlConstraintSql;
    END

    ALTER TABLE dbo.CustomerFeedbacks DROP COLUMN VideoUrl;
END
GO

IF OBJECT_ID('dbo.CustomerFeedbacks', 'U') IS NOT NULL
   AND OBJECT_ID('dbo.CustomerFeedbackMedia', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerFeedbackMedia (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        FeedbackId NVARCHAR(50) NOT NULL,
        MediaType NVARCHAR(20) NOT NULL,
        StorageUrl NVARCHAR(500) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_CustomerFeedbackMedia_SortOrder DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_CustomerFeedbackMedia_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_CustomerFeedbackMedia_Feedback FOREIGN KEY (FeedbackId) REFERENCES dbo.CustomerFeedbacks(Id)
    );
END
GO

IF OBJECT_ID('dbo.CustomerFeedbackMedia', 'U') IS NOT NULL
   AND NOT EXISTS (
       SELECT 1
       FROM sys.indexes
       WHERE object_id = OBJECT_ID(N'dbo.CustomerFeedbackMedia')
         AND name = N'IX_CustomerFeedbackMedia_Feedback'
   )
BEGIN
    CREATE INDEX IX_CustomerFeedbackMedia_Feedback ON dbo.CustomerFeedbackMedia(FeedbackId, SortOrder, CreatedAt);
END
GO
