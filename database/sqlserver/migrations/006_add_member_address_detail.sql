IF COL_LENGTH('dbo.Members', 'AddressDetail') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD AddressDetail NVARCHAR(300) NOT NULL CONSTRAINT DF_Members_AddressDetail DEFAULT '';
END
GO
