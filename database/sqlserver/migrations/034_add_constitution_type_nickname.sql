IF COL_LENGTH('dbo.ConstitutionTypes', 'NickName') IS NULL
BEGIN
    ALTER TABLE dbo.ConstitutionTypes
    ADD NickName NVARCHAR(30) NOT NULL CONSTRAINT DF_ConstitutionTypes_NickName DEFAULT N'';
END
GO

UPDATE dbo.ConstitutionTypes
SET NickName = CASE Id
    WHEN N'constitution-balanced' THEN N'平和'
    WHEN N'constitution-qi-deficiency' THEN N'气虚'
    WHEN N'constitution-yang-deficiency' THEN N'阳虚'
    WHEN N'constitution-yin-deficiency' THEN N'阴虚'
    WHEN N'constitution-phlegm-dampness' THEN N'痰湿'
    WHEN N'constitution-damp-heat' THEN N'湿热'
    WHEN N'constitution-blood-stasis' THEN N'血瘀'
    WHEN N'constitution-qi-stagnation' THEN N'气郁'
    WHEN N'constitution-special-diathesis' THEN N'特禀'
    ELSE NickName
END,
UpdatedAt = SYSUTCDATETIME()
WHERE Id IN (
    N'constitution-balanced',
    N'constitution-qi-deficiency',
    N'constitution-yang-deficiency',
    N'constitution-yin-deficiency',
    N'constitution-phlegm-dampness',
    N'constitution-damp-heat',
    N'constitution-blood-stasis',
    N'constitution-qi-stagnation',
    N'constitution-special-diathesis'
);
GO
