DECLARE @dropForeignKeys NVARCHAR(MAX) = N'';

SELECT @dropForeignKeys = @dropForeignKeys +
    N'ALTER TABLE ' + QUOTENAME(SCHEMA_NAME(parentTable.schema_id)) + N'.' + QUOTENAME(parentTable.name) +
    N' DROP CONSTRAINT ' + QUOTENAME(foreignKey.name) + N';' + CHAR(13) + CHAR(10)
FROM sys.foreign_keys AS foreignKey
JOIN sys.tables AS parentTable ON parentTable.object_id = foreignKey.parent_object_id
JOIN sys.tables AS referencedTable ON referencedTable.object_id = foreignKey.referenced_object_id
WHERE parentTable.name LIKE N'WellnessClassroom%'
   OR referencedTable.name LIKE N'WellnessClassroom%';

IF LEN(@dropForeignKeys) > 0
BEGIN
    EXEC sp_executesql @dropForeignKeys;
END
GO

DECLARE @dropTables NVARCHAR(MAX) = N'';

SELECT @dropTables = @dropTables +
    N'DROP TABLE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';' + CHAR(13) + CHAR(10)
FROM sys.tables
WHERE name LIKE N'WellnessClassroom%'
ORDER BY name DESC;

IF LEN(@dropTables) > 0
BEGIN
    EXEC sp_executesql @dropTables;
END
GO
