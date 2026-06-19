IF OBJECT_ID('dbo.CustomerFeedbacks', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.CustomerFeedbacks', 'StartTreatmentAt') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerFeedbacks
    ADD StartTreatmentAt DATETIME2 NULL;
END
GO

IF OBJECT_ID('dbo.CustomerFeedbacks', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.CustomerFeedbacks', 'StartTreatmentAt') IS NOT NULL
BEGIN
    UPDATE dbo.CustomerFeedbacks
    SET StartTreatmentAt = CreatedAt
    WHERE StartTreatmentAt IS NULL
      AND CreatedAt IS NOT NULL;
END
GO
