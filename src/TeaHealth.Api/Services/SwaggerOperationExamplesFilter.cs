using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace TeaHealth.Api.Services;

public sealed class SwaggerOperationExamplesFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        switch (operation.OperationId)
        {
            case "RegisterMember":
                SetJsonRequestExample(operation, """
                    {
                      "name": "张女士",
                      "phone": "13800138000",
                      "password": "123456",
                      "gender": "女",
                      "birthday": "1995-08-10"
                    }
                    """);
                SetJsonResponseExample(operation, "201", """
                    {
                      "member": {
                        "id": "member-001",
                        "name": "张女士",
                        "phone": "13800138000",
                        "gender": "女",
                        "birthday": "1995-08-10",
                        "role": "member"
                      }
                    }
                    """, "注册成功，返回新会员信息。");
                SetJsonResponseExample(operation, "400", """
                    {
                      "message": "手机号已注册"
                    }
                    """, "请求参数错误或手机号重复。");
                break;

            case "Login":
                SetJsonRequestExample(operation, """
                    {
                      "role": "member",
                      "phone": "13800138000",
                      "password": "123456"
                    }
                    """);
                SetJsonResponseExample(operation, "200", """
                    {
                      "user": {
                        "id": "member-001",
                        "name": "张女士",
                        "phone": "13800138000",
                        "role": "member"
                      }
                    }
                    """, "登录成功，返回当前用户。");
                break;

            case "ApplySession":
                SetJsonRequestExample(operation, """
                    {
                      "memberId": "member-001"
                    }
                    """);
                SetJsonResponseExample(operation, "201", """
                    {
                      "session": {
                        "session": {
                          "id": "session-001",
                          "sessionNo": "A-001",
                          "memberId": "member-001",
                          "status": "queued",
                          "recordingStatus": "idle"
                        },
                        "member": {
                          "id": "member-001",
                          "name": "张女士"
                        }
                      }
                    }
                    """, "成功创建待接诊会话。");
                break;

            case "SaveDiagnosis":
                SetJsonRequestExample(operation, """
                    {
                      "primaryCategoryId": "cat-piwei",
                      "secondaryCategoryId": "cat-piwei-xuruo",
                      "extraSymptoms": "饭后困倦，腹胀隐隐",
                      "otherIssues": "近期作息偏晚，饮食不规律",
                      "consultantNotes": "先以健脾轻养为主",
                      "submittedSymptoms": [
                        {
                          "id": "ss-001",
                          "primaryCategoryId": "cat-piwei",
                          "primaryName": "脾胃调理",
                          "secondaryCategoryId": "cat-piwei-xuruo",
                          "secondaryName": "脾胃虚弱",
                          "symptoms": ["饭后困倦", "腹胀隐隐"],
                          "submittedAt": "2026-04-18 10:12:10"
                        }
                      ]
                    }
                    """);
                SetJsonResponseExample(operation, "200", """
                    {
                      "diagnosis": {
                        "id": "diag-001",
                        "sessionId": "session-001",
                        "primaryCategoryId": "cat-piwei",
                        "secondaryCategoryId": "cat-piwei-xuruo",
                        "otherIssues": "近期作息偏晚，饮食不规律"
                      }
                    }
                    """, "辨证信息保存成功。");
                break;

            case "SubmitPlan":
                SetJsonRequestExample(operation, """
                    {
                      "planItems": [
                        { "productId": "prod-001", "quantity": 1, "days": 7 },
                        { "productId": "prod-010", "quantity": 2, "days": 7 }
                      ],
                      "days": 7,
                      "precautions": "饮食清淡，避免熬夜",
                      "paymentDeadline": "2026-04-19T12:00:00Z"
                    }
                    """);
                SetJsonResponseExample(operation, "200", """
                    {
                      "session": {
                        "id": "session-001",
                        "status": "plan_ready",
                        "planId": "plan-001",
                        "paymentId": "payment-001"
                      },
                      "plan": {
                        "id": "plan-001",
                        "days": 7,
                        "dailyPrice": 39.8,
                        "totalPrice": 278.6
                      },
                      "payment": {
                        "id": "payment-001",
                        "status": "pending",
                        "amount": 278.6
                      }
                    }
                    """, "方案提交成功，同时生成支付单。");
                break;

            case "PayOrder":
                SetJsonRequestExample(operation, """
                    {
                      "memberId": "member-001"
                    }
                    """);
                SetJsonResponseExample(operation, "200", """
                    {
                      "payment": {
                        "id": "payment-001",
                        "status": "paid",
                        "amount": 278.6
                      },
                      "fulfillment": {
                        "id": "fulfillment-001",
                        "status": "paid_pending_ship"
                      }
                    }
                    """, "模拟支付成功，并推进到待发货状态。");
                break;

            case "ShipFulfillment":
                SetJsonRequestExample(operation, """
                    {
                      "carrier": "顺丰",
                      "trackingNo": "SF1234567890"
                    }
                    """);
                SetJsonResponseExample(operation, "200", """
                    {
                      "fulfillment": {
                        "id": "fulfillment-001",
                        "status": "shipped",
                        "carrier": "顺丰",
                        "trackingNo": "SF1234567890"
                      }
                    }
                    """, "发货信息录入成功。");
                break;
        }
    }

    private static void SetJsonRequestExample(OpenApiOperation operation, string json)
    {
        if (operation.RequestBody?.Content is null)
        {
            return;
        }

        if (!operation.RequestBody.Content.TryGetValue("application/json", out var mediaType))
        {
            mediaType = new OpenApiMediaType();
            operation.RequestBody.Content["application/json"] = mediaType;
        }

        mediaType.Example = new OpenApiString(json);
    }

    private static void SetJsonResponseExample(OpenApiOperation operation, string statusCode, string json, string description)
    {
        if (!operation.Responses.TryGetValue(statusCode, out var response))
        {
            return;
        }

        response.Description = description;
        response.Content ??= new Dictionary<string, OpenApiMediaType>();

        if (!response.Content.TryGetValue("application/json", out var mediaType))
        {
            mediaType = new OpenApiMediaType();
            response.Content["application/json"] = mediaType;
        }

        mediaType.Example = new OpenApiString(json);
    }
}
