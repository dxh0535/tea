-- Adds confidential product formula ingredient links to food-medicine materials.

IF OBJECT_ID('dbo.ProductFoodMedicineIngredients', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductFoodMedicineIngredients (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_ProductFoodMedicineIngredients PRIMARY KEY,
        ProductId NVARCHAR(50) NOT NULL,
        MaterialId NVARCHAR(50) NOT NULL,
        AmountGrams DECIMAL(12, 3) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_ProductFoodMedicineIngredients_SortOrder DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ProductFoodMedicineIngredients_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ProductFoodMedicineIngredients_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_ProductFoodMedicineIngredients_Product FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id) ON DELETE CASCADE,
        CONSTRAINT FK_ProductFoodMedicineIngredients_Material FOREIGN KEY (MaterialId) REFERENCES dbo.FoodMedicineMaterials(Id)
    );
END
GO

IF OBJECT_ID('dbo.ProductFoodMedicineIngredients', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.ProductFoodMedicineIngredients', 'AmountGrams') IS NULL
BEGIN
    ALTER TABLE dbo.ProductFoodMedicineIngredients
    ADD AmountGrams DECIMAL(12, 3) NOT NULL CONSTRAINT DF_ProductFoodMedicineIngredients_AmountGrams DEFAULT 1;
END
GO

IF OBJECT_ID('dbo.ProductFoodMedicineIngredients', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.ProductFoodMedicineIngredients', 'UpdatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.ProductFoodMedicineIngredients
    ADD UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ProductFoodMedicineIngredients_UpdatedAt DEFAULT SYSUTCDATETIME();
END
GO

IF OBJECT_ID('dbo.ProductFoodMedicineIngredients', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_ProductFoodMedicineIngredients_AmountGrams_Positive')
BEGIN
    ALTER TABLE dbo.ProductFoodMedicineIngredients
    ADD CONSTRAINT CK_ProductFoodMedicineIngredients_AmountGrams_Positive CHECK (AmountGrams > 0);
END
GO

IF OBJECT_ID('dbo.ProductFoodMedicineIngredients', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.ProductFoodMedicineIngredients') AND name = 'IX_ProductFoodMedicineIngredients_Product')
BEGIN
    CREATE INDEX IX_ProductFoodMedicineIngredients_Product ON dbo.ProductFoodMedicineIngredients(ProductId, SortOrder, Id);
END
GO

IF OBJECT_ID('dbo.ProductFoodMedicineIngredients', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.ProductFoodMedicineIngredients') AND name = 'UX_ProductFoodMedicineIngredients_Product_Material')
BEGIN
    CREATE UNIQUE INDEX UX_ProductFoodMedicineIngredients_Product_Material ON dbo.ProductFoodMedicineIngredients(ProductId, MaterialId);
END
GO
