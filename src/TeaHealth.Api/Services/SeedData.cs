using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public static class SeedData
{
    public static PlatformState Create()
    {
        return new PlatformState
        {
            MembershipLevels = BuildMembershipLevels(),
            Consultants =
            [
                new Consultant { Id = "consultant-1", Name = "陈顾问", Account = "consultant01", Password = "123456", Status = "available" },
                new Consultant { Id = "consultant-2", Name = "林顾问", Account = "consultant02", Password = "123456", Status = "available" }
            ],
            Admins =
            [
                new AdminUser { Id = "admin-1", Name = "平台管理员", Account = "admin", Password = "admin123" }
            ],
            HomeCategorySections = BuildHomeCategorySections(),
            Categories = BuildCategories(),
            Products = BuildProducts(),
            SearchHotKeywords = BuildSearchHotKeywords()
        };
    }

    public static List<SearchHotKeyword> BuildSearchHotKeywords() =>
    [
        new() { Id = "search-hot-1", Keyword = "睡眠", SortOrder = 1, Active = true, UpdatedAt = DateTime.UtcNow },
        new() { Id = "search-hot-2", Keyword = "脾胃", SortOrder = 2, Active = true, UpdatedAt = DateTime.UtcNow },
        new() { Id = "search-hot-3", Keyword = "多梦", SortOrder = 3, Active = true, UpdatedAt = DateTime.UtcNow },
        new() { Id = "search-hot-4", Keyword = "饭后困倦", SortOrder = 4, Active = true, UpdatedAt = DateTime.UtcNow }
    ];

    private static List<HomeCategorySection> BuildHomeCategorySections() =>
    [
        new() { Id = "home-section-viscera", Code = "viscera", Title = "脏腑与辨证调理", Subtitle = "按脏腑方向查看可调理内容", MoreLabel = "查看更多", RouteType = "viscera", SortOrder = 1, Active = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow },
        new() { Id = "home-section-common", Code = "common", Title = "常见症状与亚健康", Subtitle = "按日常困扰快速找到调理方向", MoreLabel = "查看更多", RouteType = "search", SortOrder = 2, Active = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow },
        new() { Id = "home-section-chronic", Code = "chronic", Title = "慢病与专项调理", Subtitle = "按慢性与专项问题查看调理方向", MoreLabel = "查看更多", RouteType = "search", SortOrder = 3, Active = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow },
        new() { Id = "home-section-nodule", Code = "nodule", Title = "结节调理", Subtitle = "按结节部位查看调理方向", MoreLabel = "查看更多", RouteType = "nodule", SortOrder = 4, Active = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow },
        new() { Id = "home-section-polyp", Code = "polyp", Title = "息肉调理", Subtitle = "按息肉部位查看调理方向", MoreLabel = "查看更多", RouteType = "nodule", SortOrder = 5, Active = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow }
    ];

    public static List<MembershipLevel> BuildMembershipLevels() =>
    [
        new()
        {
            Key = "standard",
            Label = "普通会员",
            Benefits = "基础会员价",
            SortOrder = 1,
            Discounts =
            [
                new() { CategoryKey = "tea", CategoryLabel = "药膳茶饮", DiscountRate = 100m },
                new() { CategoryKey = "tonic", CategoryLabel = "药膳滋补", DiscountRate = 100m },
                new() { CategoryKey = "food", CategoryLabel = "药膳美食", DiscountRate = 100m }
            ]
        },
        new()
        {
            Key = "silver",
            Label = "银卡会员",
            Benefits = "轻度优惠",
            SortOrder = 2,
            Discounts =
            [
                new() { CategoryKey = "tea", CategoryLabel = "药膳茶饮", DiscountRate = 95m },
                new() { CategoryKey = "tonic", CategoryLabel = "药膳滋补", DiscountRate = 97m },
                new() { CategoryKey = "food", CategoryLabel = "药膳美食", DiscountRate = 98m }
            ]
        },
        new()
        {
            Key = "gold",
            Label = "金卡会员",
            Benefits = "核心复购会员",
            SortOrder = 3,
            Discounts =
            [
                new() { CategoryKey = "tea", CategoryLabel = "药膳茶饮", DiscountRate = 90m },
                new() { CategoryKey = "tonic", CategoryLabel = "药膳滋补", DiscountRate = 93m },
                new() { CategoryKey = "food", CategoryLabel = "药膳美食", DiscountRate = 95m }
            ]
        },
        new()
        {
            Key = "platinum",
            Label = "黑金会员",
            Benefits = "高净值专属优惠",
            SortOrder = 4,
            Discounts =
            [
                new() { CategoryKey = "tea", CategoryLabel = "药膳茶饮", DiscountRate = 85m },
                new() { CategoryKey = "tonic", CategoryLabel = "药膳滋补", DiscountRate = 90m },
                new() { CategoryKey = "food", CategoryLabel = "药膳美食", DiscountRate = 92m }
            ]
        }
    ];

    private static List<SyndromeCategory> BuildCategories() =>
    [
        new()
        {
            Id = "cat-primary-1",
            Name = "脾胃调理",
            SortOrder = 1,
            HomeGroup = "viscera",
            HomeSectionId = "home-section-viscera",
            Active = true,
            Children =
            [
                new() { Id = "cat-secondary-1", Name = "脾胃虚弱", SortOrder = 1, Active = true },
                new() { Id = "cat-secondary-2", Name = "食欲不振", SortOrder = 2, Active = true },
                new() { Id = "cat-secondary-3", Name = "消化负担重", SortOrder = 3, Active = true }
            ]
        },
        new()
        {
            Id = "cat-primary-2",
            Name = "睡眠调理",
            SortOrder = 2,
            HomeGroup = "common_disease",
            HomeSectionId = "home-section-common",
            Active = true,
            Children =
            [
                new() { Id = "cat-secondary-4", Name = "入睡困难", SortOrder = 1, Active = true },
                new() { Id = "cat-secondary-5", Name = "多梦易醒", SortOrder = 2, Active = true },
                new() { Id = "cat-secondary-6", Name = "睡后乏力", SortOrder = 3, Active = true }
            ]
        },
        new()
        {
            Id = "cat-primary-3",
            Name = "气血调理",
            SortOrder = 3,
            HomeGroup = "common_disease",
            HomeSectionId = "home-section-common",
            Active = true,
            Children =
            [
                new() { Id = "cat-secondary-7", Name = "气血不足", SortOrder = 1, Active = true },
                new() { Id = "cat-secondary-8", Name = "容易疲劳", SortOrder = 2, Active = true },
                new() { Id = "cat-secondary-9", Name = "面色欠佳", SortOrder = 3, Active = true }
            ]
        },
        new()
        {
            Id = "cat-primary-4",
            Name = "女性养护",
            SortOrder = 4,
            HomeGroup = "common_disease",
            HomeSectionId = "home-section-chronic",
            Active = true,
            Children =
            [
                new() { Id = "cat-secondary-10", Name = "经期调理", SortOrder = 1, Active = true },
                new() { Id = "cat-secondary-11", Name = "宫寒偏重", SortOrder = 2, Active = true },
                new() { Id = "cat-secondary-12", Name = "产后恢复", SortOrder = 3, Active = true }
            ]
        },
        new()
        {
            Id = "cat-primary-5",
            Name = "代谢轻养",
            SortOrder = 5,
            HomeGroup = "common_disease",
            HomeSectionId = "home-section-common",
            Active = true,
            Children =
            [
                new() { Id = "cat-secondary-13", Name = "湿气偏重", SortOrder = 1, Active = true },
                new() { Id = "cat-secondary-14", Name = "易浮肿", SortOrder = 2, Active = true },
                new() { Id = "cat-secondary-15", Name = "体态管理", SortOrder = 3, Active = true }
            ]
        }
    ];

    private static List<Product> BuildProducts()
    {
        var configs = new[]
        {
            new
            {
                Line = "药膳茶饮",
                Count = 60,
                Prefix = "TY",
                BasePrice = 39m,
                Names = new[] { "清润", "和胃", "安神", "舒郁", "轻畅", "温养", "益气", "平衡", "明颜", "顺时" },
                Tags = new[] { "气虚", "脾胃", "睡眠", "压力", "代谢", "养颜" }
            },
            new
            {
                Line = "药膳滋补",
                Count = 30,
                Prefix = "ZB",
                BasePrice = 88m,
                Names = new[] { "玉润", "元气", "和元", "暖养", "扶正", "本草", "固本", "调元" },
                Tags = new[] { "体虚", "耐力", "气血", "恢复", "怕冷", "免疫" }
            },
            new
            {
                Line = "药膳美食",
                Count = 24,
                Prefix = "MS",
                BasePrice = 29m,
                Names = new[] { "轻养", "暖心", "谷香", "和味", "晨活", "鲜养", "元味", "轻补" },
                Tags = new[] { "早餐", "代餐", "脾胃", "便捷", "低负担", "日常滋养" }
            }
        };

        var list = new List<Product>();
        var id = 1;
        foreach (var config in configs)
        {
            for (var index = 0; index < config.Count; index++)
            {
                var tagA = config.Tags[index % config.Tags.Length];
                var tagB = config.Tags[(index + 2) % config.Tags.Length];
                list.Add(new Product
                {
                    Id = $"p{id++}",
                    Sku = $"{config.Prefix}{index + 1:000}",
                    ProductNumber = $"{list.Count + 1:0000}",
                    Name = $"{config.Names[index % config.Names.Length]}{config.Line.Replace("药膳", string.Empty)}{index + 1}号",
                    Line = config.Line,
                    Price = config.BasePrice + (index % 5) * 6,
                    Tags = [tagA, tagB],
                    SuitableFor = $"{tagA}、{tagB} 倾向人群",
                    Contraindications = "孕期、特殊疾病及药物使用人群需先咨询专业人员",
                    Active = true,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        list.AddRange(BuildAddonProducts());

        return list;
    }

    private static IEnumerable<Product> BuildAddonProducts() =>
    [
        new Product
        {
            Id = "addon-demo-1",
            Sku = "AD001",
            ProductNumber = "0115",
            Name = "陈皮和胃小方",
            Line = "药膳茶饮",
            Price = 16m,
            SortOrder = 1001,
            PrimaryCategoryId = "cat-primary-1",
            SecondaryCategoryId = "cat-secondary-1",
            ExtraSymptomIds = ["extra-1", "extra-2"],
            Tags = ["附品", "脾胃", "饭后困倦"],
            SuitableFor = "饭后困倦、腹胀隐隐人群的辅助加配",
            Contraindications = "胃酸明显偏多或特殊疾病人群请先咨询专业人员",
            Active = true,
            CreatedAt = DateTime.UtcNow
        },
        new Product
        {
            Id = "addon-demo-2",
            Sku = "AD002",
            ProductNumber = "0116",
            Name = "百合安睡小方",
            Line = "药膳滋补",
            Price = 22m,
            SortOrder = 1002,
            PrimaryCategoryId = "cat-primary-2",
            SecondaryCategoryId = "cat-secondary-5",
            ExtraSymptomIds = ["extra-13", "extra-14"],
            Tags = ["附品", "睡眠", "醒后口干"],
            SuitableFor = "醒后口干、多梦易醒人群的辅助加配",
            Contraindications = "孕期及特殊体质人群请先咨询专业人员",
            Active = true,
            CreatedAt = DateTime.UtcNow
        },
        new Product
        {
            Id = "addon-demo-3",
            Sku = "AD003",
            ProductNumber = "0117",
            Name = "轻盈代谢小点",
            Line = "药膳美食",
            Price = 18m,
            SortOrder = 1003,
            PrimaryCategoryId = "cat-primary-5",
            SecondaryCategoryId = "cat-secondary-13",
            ExtraSymptomIds = ["extra-37", "extra-38"],
            Tags = ["附品", "代谢", "大便偏溏"],
            SuitableFor = "身体困重、大便偏溏场景下的辅助加配",
            Contraindications = "脾胃极度虚弱或特殊疾病人群请先咨询专业人员",
            Active = true,
            CreatedAt = DateTime.UtcNow
        }
    ];
}
