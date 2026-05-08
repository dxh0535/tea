"use strict";

function now() {
  return new Date().toISOString();
}

function buildProducts() {
  const configs = [
    {
      line: "药膳茶饮",
      count: 60,
      skuPrefix: "TY",
      basePrice: 39,
      names: ["清润", "和胃", "安神", "舒郁", "轻畅", "温养", "益气", "平衡", "明颜", "顺时"],
      tags: ["气虚", "脾胃", "睡眠", "压力", "代谢", "肤色"]
    },
    {
      line: "药膳滋补",
      count: 30,
      skuPrefix: "ZB",
      basePrice: 88,
      names: ["玉润", "元气", "和元", "暖养", "扶正", "本草", "固本", "调元"],
      tags: ["体虚", "耐力", "气血", "恢复", "怕冷", "免疫"]
    },
    {
      line: "药膳美食",
      count: 24,
      skuPrefix: "MS",
      basePrice: 29,
      names: ["轻养", "暖心", "谷香", "和味", "晨活", "鲜养", "元味", "轻补"],
      tags: ["早餐", "代餐", "脾胃", "便捷", "低负担", "日常滋养"]
    }
  ];

  let id = 1;
  const products = [];

  configs.forEach((config) => {
    for (let index = 0; index < config.count; index += 1) {
      const namePrefix = config.names[index % config.names.length];
      const tagA = config.tags[index % config.tags.length];
      const tagB = config.tags[(index + 2) % config.tags.length];
      products.push({
        id: `p${id}`,
        sku: `${config.skuPrefix}${String(index + 1).padStart(3, "0")}`,
        name: `${namePrefix}${config.line.replace("药膳", "")}${index + 1}号`,
        line: config.line,
        price: config.basePrice + (index % 5) * 6,
        tags: [tagA, tagB],
        suitableFor: `${tagA}、${tagB}倾向人群`,
        contraindications: "孕期、特殊疾病及药物使用人群需先咨询专业人员",
        active: true,
        createdAt: now()
      });
      id += 1;
    }
  });

  return products;
}

function buildCategories() {
  return [
    {
      id: "cat-primary-1",
      name: "脾胃调理",
      sortOrder: 1,
      active: true,
      children: [
        { id: "cat-secondary-1", name: "脾胃虚弱", sortOrder: 1, active: true },
        { id: "cat-secondary-2", name: "食欲不振", sortOrder: 2, active: true },
        { id: "cat-secondary-3", name: "消化负担重", sortOrder: 3, active: true }
      ]
    },
    {
      id: "cat-primary-2",
      name: "睡眠调理",
      sortOrder: 2,
      active: true,
      children: [
        { id: "cat-secondary-4", name: "入睡困难", sortOrder: 1, active: true },
        { id: "cat-secondary-5", name: "多梦易醒", sortOrder: 2, active: true },
        { id: "cat-secondary-6", name: "睡后乏力", sortOrder: 3, active: true }
      ]
    },
    {
      id: "cat-primary-3",
      name: "气血调理",
      sortOrder: 3,
      active: true,
      children: [
        { id: "cat-secondary-7", name: "气血不足", sortOrder: 1, active: true },
        { id: "cat-secondary-8", name: "容易疲劳", sortOrder: 2, active: true },
        { id: "cat-secondary-9", name: "面色欠佳", sortOrder: 3, active: true }
      ]
    },
    {
      id: "cat-primary-4",
      name: "女性养护",
      sortOrder: 4,
      active: true,
      children: [
        { id: "cat-secondary-10", name: "经期调理", sortOrder: 1, active: true },
        { id: "cat-secondary-11", name: "宫寒偏重", sortOrder: 2, active: true },
        { id: "cat-secondary-12", name: "产后恢复", sortOrder: 3, active: true }
      ]
    },
    {
      id: "cat-primary-5",
      name: "代谢轻养",
      sortOrder: 5,
      active: true,
      children: [
        { id: "cat-secondary-13", name: "湿气偏重", sortOrder: 1, active: true },
        { id: "cat-secondary-14", name: "易浮肿", sortOrder: 2, active: true },
        { id: "cat-secondary-15", name: "体态管理", sortOrder: 3, active: true }
      ]
    }
  ];
}

function createSeedData() {
  return {
    meta: {
      nextIds: {
        member: 1,
        session: 1,
        diagnosis: 1,
        plan: 1,
        payment: 1,
        fulfillment: 1,
        media: 1,
        signal: 1
      }
    },
    members: [],
    consultants: [
      {
        id: "consultant-1",
        name: "陈顾问",
        account: "consultant01",
        password: "123456",
        role: "consultant",
        status: "available"
      },
      {
        id: "consultant-2",
        name: "林顾问",
        account: "consultant02",
        password: "123456",
        role: "consultant",
        status: "available"
      }
    ],
    admins: [
      {
        id: "admin-1",
        name: "平台管理员",
        account: "admin",
        password: "admin123",
        role: "admin"
      }
    ],
    categories: buildCategories(),
    products: buildProducts(),
    sessions: [],
    diagnosisRecords: [],
    therapyPlans: [],
    paymentOrders: [],
    fulfillmentOrders: [],
    mediaAssets: [],
    signalMessages: [],
    actionLogs: []
  };
}

module.exports = {
  createSeedData
};
