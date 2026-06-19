SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.CustomerFeedbacks', 'U') IS NOT NULL
   AND OBJECT_ID('dbo.CustomerFeedbackMedia', 'U') IS NOT NULL
BEGIN
    DECLARE @Feedbacks TABLE (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        PrimaryCategoryId NVARCHAR(50) NOT NULL,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        AnonymousName NVARCHAR(80) NOT NULL,
        AgeRange NVARCHAR(20) NOT NULL,
        DirectionText NVARCHAR(100) NOT NULL,
        CycleText NVARCHAR(50) NOT NULL,
        Title NVARCHAR(100) NOT NULL,
        Summary NVARCHAR(300) NOT NULL,
        Content NVARCHAR(MAX) NOT NULL,
        EffectTags NVARCHAR(300) NOT NULL,
        SortOrder INT NOT NULL,
        CreatedAt DATETIME2 NOT NULL,
        UpdatedAt DATETIME2 NOT NULL
    );

    INSERT INTO @Feedbacks (
        Id,
        PrimaryCategoryId,
        SecondaryCategoryId,
        AnonymousName,
        AgeRange,
        DirectionText,
        CycleText,
        Title,
        Summary,
        Content,
        EffectTags,
        SortOrder,
        CreatedAt,
        UpdatedAt
    )
    VALUES
        (N'feedback-seed-001', N'cat-primary-1', N'cat-secondary-1', N'张女士', N'32岁 · 教师', N'睡前轻养', N'7天', N'酸枣仁百合茶', N'睡得踏实了，早上不再头昏沉。', N'之前晚上容易翻来覆去，连续饮用一周后入睡更顺，早起精神轻松很多。', N'睡眠轻养,情绪放松,图片记录', 2, CONVERT(DATETIME2, '2026-05-10T09:18:00'), CONVERT(DATETIME2, '2026-05-16T09:18:00')),
        (N'feedback-seed-002', N'cat-primary-5', N'cat-secondary-13', N'李女士', N'28岁 · 白领', N'饭后轻饮', N'14天', N'陈皮山楂茶', N'口气轻了，吃饭也更香了。', N'饭后胀满和困倦感明显少了，舌苔也比之前清爽，日常工作状态更稳。', N'饭后轻饮,脾胃轻养,图片记录', 3, CONVERT(DATETIME2, '2026-05-06T10:30:00'), CONVERT(DATETIME2, '2026-05-14T10:30:00')),
        (N'feedback-seed-003', N'cat-primary-2', N'cat-secondary-4', N'王女士', N'26岁 · 职场新人', N'夜间轻养', N'21天', N'红枣桂圆茶', N'气色红润了，同事都说我变美了。', N'以前手脚偏凉、晚上睡不沉，坚持三周后脸色更好，白天也不容易犯困。', N'女士气色,睡眠轻养,视频记录', 4, CONVERT(DATETIME2, '2026-05-03T08:45:00'), CONVERT(DATETIME2, '2026-05-12T08:45:00')),
        (N'feedback-seed-004', N'cat-primary-3', N'cat-secondary-8', N'陈先生', N'35岁 · 运营', N'熬夜调养', N'10天', N'桑叶荷叶茶', N'熬夜后状态不崩，第二天也有精神。', N'以前加班后很难缓过来，喝了十天后困重感下降，下午精神头更足。', N'熬夜调养,疲劳恢复,图片记录', 5, CONVERT(DATETIME2, '2026-05-01T14:12:00'), CONVERT(DATETIME2, '2026-05-10T14:12:00')),
        (N'feedback-seed-005', N'cat-primary-4', N'cat-secondary-10', N'刘女士', N'30岁 · 设计师', N'经期调理', N'21天', N'玫瑰姜枣茶', N'经前不适少了，整个人轻松很多。', N'经前腰腹酸胀和情绪波动改善明显，周期前后的睡眠也更稳定。', N'经期调理,女性养护,图片记录', 6, CONVERT(DATETIME2, '2026-04-29T11:20:00'), CONVERT(DATETIME2, '2026-05-09T11:20:00')),
        (N'feedback-seed-006', N'cat-primary-12', N'cat-secondary-20', N'赵先生', N'46岁 · 管理', N'日常轻养', N'15天', N'决明子菊花茶', N'饭局后不那么沉，头也清爽些。', N'应酬比较多，搭配清淡饮食后，连续半个月感觉头部沉重感减少。', N'四高轻养,日常管理,图片记录', 7, CONVERT(DATETIME2, '2026-04-28T16:05:00'), CONVERT(DATETIME2, '2026-05-08T16:05:00')),
        (N'feedback-seed-007', N'cat-primary-12', N'cat-secondary-21', N'孙先生', N'42岁 · 销售', N'餐后轻养', N'28天', N'山楂荷叶茶', N'油腻感轻了，身体没那么累。', N'之前外食多、饭后很困，坚持一个月后餐后负担感下降，走路也轻松些。', N'餐后轻养,四高管理,视频记录', 8, CONVERT(DATETIME2, '2026-04-24T13:40:00'), CONVERT(DATETIME2, '2026-05-07T13:40:00')),
        (N'feedback-seed-008', N'cat-primary-5', N'cat-secondary-15', N'周女士', N'34岁 · 宝妈', N'体态管理', N'18天', N'茯苓薏米茶', N'身体没那么肿，穿衣服松快了。', N'以前早上起来脸和腿容易浮，搭配规律饮食后，整个人轻盈不少。', N'体态管理,湿气轻养,图片记录', 9, CONVERT(DATETIME2, '2026-04-23T09:50:00'), CONVERT(DATETIME2, '2026-05-06T09:50:00')),
        (N'feedback-seed-009', N'cat-primary-4', N'cat-secondary-11', N'吴女士', N'29岁 · 财务', N'暖养调理', N'21天', N'姜枣桂圆茶', N'手脚暖了，晚上睡前舒服很多。', N'办公室久坐后容易发凉，连续饮用后下班回家也没那么怕冷。', N'暖养调理,女性养护,图片记录', 10, CONVERT(DATETIME2, '2026-04-21T18:20:00'), CONVERT(DATETIME2, '2026-05-05T18:20:00')),
        (N'feedback-seed-010', N'cat-primary-3', N'cat-secondary-7', N'郑女士', N'39岁 · 店主', N'气血调养', N'14天', N'黄芪红枣茶', N'说话有力了，下午不那么虚。', N'平时忙起来顾不上吃饭，调养两周后疲惫感减轻，脸色也比之前亮。', N'气血调养,精神恢复,图片记录', 11, CONVERT(DATETIME2, '2026-04-20T12:26:00'), CONVERT(DATETIME2, '2026-05-04T12:26:00'));

    MERGE dbo.CustomerFeedbacks AS target
    USING @Feedbacks AS source
        ON target.Id = source.Id
    WHEN MATCHED THEN
        UPDATE SET
            PrimaryCategoryId = source.PrimaryCategoryId,
            SecondaryCategoryId = source.SecondaryCategoryId,
            AnonymousName = source.AnonymousName,
            AgeRange = source.AgeRange,
            DirectionText = source.DirectionText,
            CycleText = source.CycleText,
            Title = source.Title,
            Summary = source.Summary,
            Content = source.Content,
            EffectTags = source.EffectTags,
            SortOrder = source.SortOrder,
            Featured = 1,
            Active = 1,
            CreatedAt = source.CreatedAt,
            UpdatedAt = source.UpdatedAt
    WHEN NOT MATCHED THEN
        INSERT (
            Id,
            PrimaryCategoryId,
            SecondaryCategoryId,
            AnonymousName,
            AgeRange,
            DirectionText,
            CycleText,
            Title,
            Summary,
            Content,
            EffectTags,
            SortOrder,
            Featured,
            Active,
            CreatedAt,
            UpdatedAt
        )
        VALUES (
            source.Id,
            source.PrimaryCategoryId,
            source.SecondaryCategoryId,
            source.AnonymousName,
            source.AgeRange,
            source.DirectionText,
            source.CycleText,
            source.Title,
            source.Summary,
            source.Content,
            source.EffectTags,
            source.SortOrder,
            1,
            1,
            source.CreatedAt,
            source.UpdatedAt
        );

    DELETE media
    FROM dbo.CustomerFeedbackMedia AS media
    INNER JOIN @Feedbacks AS feedback
        ON feedback.Id = media.FeedbackId;

    INSERT INTO dbo.CustomerFeedbackMedia (
        Id,
        FeedbackId,
        MediaType,
        MediaStage,
        StorageUrl,
        SortOrder,
        CreatedAt
    )
    SELECT
        CONCAT(N'feedback-media-seed-', RIGHT(CONCAT(N'000', ROW_NUMBER() OVER (ORDER BY feedback.SortOrder, stage.SortOrder)), 3)),
        feedback.Id,
        stage.MediaType,
        stage.MediaStage,
        CONCAT(N'https://picsum.photos/seed/', feedback.Id, N'-', stage.MediaStage, N'-', stage.SortOrder, N'/480/360'),
        stage.SortOrder,
        feedback.UpdatedAt
    FROM @Feedbacks AS feedback
    CROSS APPLY (
        VALUES
            (N'image', N'before', 1),
            (N'image', N'after', 1)
    ) AS stage(MediaType, MediaStage, SortOrder);

    INSERT INTO dbo.CustomerFeedbackMedia (
        Id,
        FeedbackId,
        MediaType,
        MediaStage,
        StorageUrl,
        SortOrder,
        CreatedAt
    )
    VALUES
        (N'feedback-media-seed-video-001', N'feedback-seed-003', N'video', N'after', N'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4', 2, CONVERT(DATETIME2, '2026-05-12T08:45:00')),
        (N'feedback-media-seed-video-002', N'feedback-seed-007', N'video', N'after', N'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4', 2, CONVERT(DATETIME2, '2026-05-07T13:40:00'));

    IF OBJECT_ID('dbo.CustomerFeedbackSymptomLinks', 'U') IS NOT NULL
    BEGIN
        DECLARE @SymptomLinks TABLE (
            FeedbackId NVARCHAR(50) NOT NULL,
            SymptomType NVARCHAR(20) NOT NULL,
            SymptomId NVARCHAR(50) NOT NULL,
            SortOrder INT NOT NULL
        );

        INSERT INTO @SymptomLinks (FeedbackId, SymptomType, SymptomId, SortOrder)
        VALUES
            (N'feedback-seed-001', N'common', N'common-1', 1),
            (N'feedback-seed-001', N'extra', N'extra-1', 2),
            (N'feedback-seed-002', N'extra', N'extra-37', 1),
            (N'feedback-seed-002', N'extra', N'extra-38', 2),
            (N'feedback-seed-003', N'extra', N'extra-10', 1),
            (N'feedback-seed-003', N'extra', N'extra-11', 2),
            (N'feedback-seed-004', N'extra', N'extra-22', 1),
            (N'feedback-seed-004', N'extra', N'extra-24', 2),
            (N'feedback-seed-005', N'extra', N'extra-28', 1),
            (N'feedback-seed-005', N'extra', N'extra-30', 2),
            (N'feedback-seed-008', N'extra', N'extra-43', 1),
            (N'feedback-seed-008', N'extra', N'extra-44', 2),
            (N'feedback-seed-009', N'extra', N'extra-31', 1),
            (N'feedback-seed-009', N'extra', N'extra-32', 2),
            (N'feedback-seed-010', N'extra', N'extra-19', 1),
            (N'feedback-seed-010', N'extra', N'extra-21', 2);

        DELETE links
        FROM dbo.CustomerFeedbackSymptomLinks AS links
        INNER JOIN @Feedbacks AS feedback
            ON feedback.Id = links.FeedbackId;

        INSERT INTO dbo.CustomerFeedbackSymptomLinks (
            FeedbackId,
            SymptomType,
            SymptomId,
            SortOrder
        )
        SELECT
            symptom.FeedbackId,
            symptom.SymptomType,
            symptom.SymptomId,
            symptom.SortOrder
        FROM @SymptomLinks AS symptom
        WHERE (
                symptom.SymptomType = N'common'
                AND EXISTS (SELECT 1 FROM dbo.CommonSymptoms AS common WHERE common.Id = symptom.SymptomId)
            )
            OR (
                symptom.SymptomType = N'extra'
                AND EXISTS (SELECT 1 FROM dbo.ExtraSymptoms AS extra WHERE extra.Id = symptom.SymptomId)
            );
    END;
END
GO
