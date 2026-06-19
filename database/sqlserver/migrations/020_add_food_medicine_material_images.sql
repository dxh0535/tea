-- Adds image URLs to food-medicine materials and assigns bundled PNG thumbnails.

IF OBJECT_ID('dbo.FoodMedicineMaterials', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.FoodMedicineMaterials', 'ImageUrl') IS NULL
BEGIN
    ALTER TABLE dbo.FoodMedicineMaterials
    ADD ImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_FoodMedicineMaterials_ImageUrl DEFAULT '';
END
GO

IF OBJECT_ID('dbo.FoodMedicineMaterials', 'U') IS NOT NULL
BEGIN
    UPDATE dbo.FoodMedicineMaterials
    SET ImageUrl = CONCAT('/assets/food-medicine-materials/', Id, '.png'),
        UpdatedAt = SYSUTCDATETIME()
    WHERE ISNULL(ImageUrl, '') = ''
      AND Id LIKE 'fm-[0-9][0-9][0-9]';
END
GO
