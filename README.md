# 食疗养生平台

当前实现已切换为你指定的技术栈：

- 后端：`ASP.NET Core (.NET 10)`
- 数据库：`SQL Server`
- 前端：`Vue 3 + Vite`

## 主路径说明

- 后端唯一主路径：[src/TeaHealth.Api](./src/TeaHealth.Api)
- 管理后台：[apps/tea-web](./apps/tea-web)
- 会员端：[apps/tea-member-mobile](./apps/tea-member-mobile)
- 顾问端：[apps/tea-consultant](./apps/tea-consultant)
- 旧 Node 原型 `server/` 已删除，不再作为开发、测试或生产入口。

## 已实现内容

- 会员注册 / 登录
- 会员申请食疗连线
- 顾问登录、查看待接线队列、接受会话
- 顾问录入调理分类、附加症状、其他问题、实时备注
- 顾问检索商品并提交食疗方案
- 用户在线支付
- 后台检索会员档案、查看会话与订单、执行发货
- SQL Server 持久化
- 媒体、信令相关接口预留：`/assets`、`/signaling`

## 启动方式

推荐一键启动全部服务：

```bash
start-all.cmd
```

停止全部服务：

```bash
stop-all.cmd
```

手动启动后端：

```bash
dotnet restore src/TeaHealth.Api/TeaHealth.Api.csproj
dotnet run --project src/TeaHealth.Api --urls http://localhost:5188
```

手动启动前端：

```bash
cd apps/tea-web
npm install
npm run dev
```

三端前端默认代理到 `http://localhost:5188`。

## 演示账号

- 管理员：`admin / admin123`
- 顾问 1：`consultant01 / 123456`
- 顾问 2：`consultant02 / 123456`

## 数据说明

- 使用数据库连接：`Server=localhost;Database=tea;User ID=tea;Password=tea@635241`
- 当前原型将平台业务数据持久化到 SQL Server 规范化业务表
- 生产库升级顺序：先备份数据库，再执行 `database/sqlserver/migrate.ps1`，最后启动 API
- API 启动只校验数据库结构，不再自动执行主建表脚本或破坏性结构变更
- 媒体文件存放在 `storage/assets/`
- 已生成三大产品线种子数据：
  - 药膳茶饮 60 款
  - 药膳滋补 30 款
  - 药膳美食 24 款
