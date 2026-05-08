using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class SwaggerSchemaDescriptionFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type == typeof(MemberRegisterRequest))
        {
            schema.Description = "会员注册请求。";
            Describe(schema, "name", "会员姓名。");
            Describe(schema, "phone", "会员手机号，作为登录账号。");
            Describe(schema, "password", "登录密码。");
            Describe(schema, "gender", "性别，可选。");
            Describe(schema, "birthday", "生日，可选。");
        }

        if (context.Type == typeof(LoginRequest))
        {
            schema.Description = "统一登录请求。";
            Describe(schema, "role", "角色：member、consultant、admin。");
            Describe(schema, "phone", "会员手机号，member 登录时使用。");
            Describe(schema, "password", "登录密码。");
            Describe(schema, "account", "顾问或管理员账号。");
        }

        if (context.Type == typeof(MemberOnlyRequest))
        {
            schema.Description = "只需要会员标识的请求。";
            Describe(schema, "memberId", "会员 ID。");
        }

        if (context.Type == typeof(AcceptRequest))
        {
            schema.Description = "顾问接诊或结束会话请求。";
            Describe(schema, "consultantId", "顾问 ID。");
        }

        if (context.Type == typeof(SubmittedSymptomRecordRequest))
        {
            schema.Description = "已提交症状项。";
            Describe(schema, "id", "前端生成的临时记录 ID。");
            Describe(schema, "primaryCategoryId", "调理大类 ID。");
            Describe(schema, "primaryName", "调理大类名称。");
            Describe(schema, "secondaryCategoryId", "二级症候 ID。");
            Describe(schema, "secondaryName", "二级症候名称。");
            Describe(schema, "symptoms", "当前二级症候下勾选的附加症状列表。");
            Describe(schema, "submittedAt", "提交时间文本。");
        }

        if (context.Type == typeof(DiagnosisRequest))
        {
            schema.Description = "辨证录入请求。";
            Describe(schema, "primaryCategoryId", "调理大类 ID。");
            Describe(schema, "secondaryCategoryId", "二级症候 ID。");
            Describe(schema, "extraSymptoms", "附加症状的自由文本汇总。");
            Describe(schema, "otherIssues", "综合补充说明。");
            Describe(schema, "consultantNotes", "顾问备注。");
            Describe(schema, "submittedSymptoms", "已提交症状列表。");
        }

        if (context.Type == typeof(PlanLineRequest))
        {
            schema.Description = "方案单个产品行。";
            Describe(schema, "productId", "产品 ID。");
            Describe(schema, "quantity", "产品数量。");
            Describe(schema, "days", "该产品单独调理天数，可为空；为空时默认继承统一调理天数。");
        }

        if (context.Type == typeof(PlanRequest))
        {
            schema.Description = "食疗方案提交请求。";
            Describe(schema, "planItems", "推荐产品列表。");
            Describe(schema, "days", "统一调理天数。");
            Describe(schema, "precautions", "注意事项。");
            Describe(schema, "paymentDeadline", "支付截止时间。");
        }

        if (context.Type == typeof(ShipmentRequest))
        {
            schema.Description = "发货信息请求。";
            Describe(schema, "carrier", "物流公司名称。");
            Describe(schema, "trackingNo", "物流单号。");
        }

        if (context.Type == typeof(MediaRequest))
        {
            schema.Description = "媒体资源保存请求。";
            Describe(schema, "type", "资源类型：recording 或 screenshot。");
            Describe(schema, "dataUrl", "媒体数据地址或 base64 内容。");
            Describe(schema, "operatorId", "操作人 ID。");
        }

        if (context.Type == typeof(ConsultationSession))
        {
            schema.Description = "视频接诊会话。";
            Describe(schema, "sessionNo", "会话编号。");
            Describe(schema, "memberId", "会员 ID。");
            Describe(schema, "consultantId", "顾问 ID。");
            Describe(schema, "status", "会话状态：queued、active、completed、plan_ready、paid。");
            Describe(schema, "queuedAt", "排队时间。");
            Describe(schema, "acceptedAt", "接诊时间。");
            Describe(schema, "endedAt", "结束时间。");
            Describe(schema, "recordingStatus", "录制状态：idle、recording、completed、failed。");
        }

        if (context.Type == typeof(DiagnosisRecord))
        {
            schema.Description = "辨证记录。";
            Describe(schema, "primaryCategoryId", "调理大类 ID。");
            Describe(schema, "secondaryCategoryId", "二级症候 ID。");
            Describe(schema, "extraSymptoms", "附加症状文本。");
            Describe(schema, "otherIssues", "综合补充。");
            Describe(schema, "consultantNotes", "顾问备注。");
            Describe(schema, "submittedSymptoms", "已提交症状集合。");
            Describe(schema, "updatedAt", "更新时间。");
        }

        if (context.Type == typeof(TherapyPlan))
        {
            schema.Description = "食疗方案。";
            Describe(schema, "planItems", "方案产品列表。");
            Describe(schema, "dailyPrice", "按日折算价格。");
            Describe(schema, "days", "统一调理天数。");
            Describe(schema, "totalPrice", "方案总价。");
            Describe(schema, "precautions", "注意事项。");
            Describe(schema, "paymentDeadline", "支付截止时间。");
        }

        if (context.Type == typeof(PaymentOrder))
        {
            schema.Description = "支付订单。";
            Describe(schema, "amount", "支付金额。");
            Describe(schema, "status", "支付状态：pending 或 paid。");
            Describe(schema, "createdAt", "创建时间。");
            Describe(schema, "paidAt", "支付时间。");
        }

        if (context.Type == typeof(FulfillmentOrder))
        {
            schema.Description = "履约订单。";
            Describe(schema, "status", "履约状态：paid_pending_ship、shipped、delivered、completed。");
            Describe(schema, "carrier", "物流公司。");
            Describe(schema, "trackingNo", "物流单号。");
            Describe(schema, "shippedAt", "发货时间。");
            Describe(schema, "deliveredAt", "签收时间。");
        }

        if (context.Type == typeof(MediaAsset))
        {
            schema.Description = "媒体资源。";
            Describe(schema, "type", "资源类型：recording 或 screenshot。");
            Describe(schema, "storageUrl", "文件存储地址。");
            Describe(schema, "capturedAt", "生成时间。");
            Describe(schema, "operatorId", "操作人 ID。");
        }

        if (context.Type == typeof(SessionBundle))
        {
            schema.Description = "会话全量聚合对象，供顾问端和后台展示。";
            Describe(schema, "session", "会话主体。");
            Describe(schema, "member", "会员信息。");
            Describe(schema, "consultant", "顾问信息。");
            Describe(schema, "diagnosis", "辨证记录。");
            Describe(schema, "plan", "食疗方案。");
            Describe(schema, "payment", "支付订单。");
            Describe(schema, "fulfillment", "履约订单。");
            Describe(schema, "mediaAssets", "截图与录制文件。");
        }
    }

    private static void Describe(OpenApiSchema schema, string propertyName, string description)
    {
        if (schema.Properties.TryGetValue(propertyName, out var property))
        {
            property.Description = description;
        }
    }
}
