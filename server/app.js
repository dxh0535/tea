"use strict";

const http = require("http");
const path = require("path");
const url = require("url");
const { loadDb, saveDb, nextId } = require("./store");
const {
  now,
  sendJson,
  sendText,
  notFound,
  badRequest,
  readJson,
  parseBodyDataUrl,
  writeAssetFile,
  serveFile,
  routeMatch,
  currency
} = require("./utils");

const publicDir = path.join(__dirname, "..", "public");
const storageDir = path.join(__dirname, "..", "storage");
const assetDir = path.join(storageDir, "assets");

function sanitizePublicPath(pathname) {
  const normalized = path.normalize(path.join(publicDir, pathname.replace(/^\/+/, "")));
  if (!normalized.startsWith(publicDir)) {
    return null;
  }
  return normalized;
}

function sanitizeStoragePath(pathname) {
  const normalized = path.normalize(path.join(storageDir, pathname.replace(/^\/+/, "")));
  if (!normalized.startsWith(storageDir)) {
    return null;
  }
  return normalized;
}

function addLog(db, action, payload) {
  db.actionLogs.push({
    id: `${Date.now()}-${Math.random().toString(16).slice(2, 8)}`,
    action,
    payload,
    createdAt: now()
  });
}

function getSessionBundle(db, session) {
  const diagnosis = db.diagnosisRecords.find((item) => item.sessionId === session.id) || null;
  const plan = db.therapyPlans.find((item) => item.sessionId === session.id) || null;
  const payment = db.paymentOrders.find((item) => item.sessionId === session.id) || null;
  const fulfillment = db.fulfillmentOrders.find((item) => item.sessionId === session.id) || null;
  const mediaAssets = db.mediaAssets.filter((item) => item.sessionId === session.id);
  const member = db.members.find((item) => item.id === session.memberId) || null;
  const consultant = db.consultants.find((item) => item.id === session.consultantId) || null;

  return {
    ...session,
    member,
    consultant,
    diagnosis,
    plan,
    payment,
    fulfillment,
    mediaAssets
  };
}

function findSecondaryCategory(db, id) {
  for (const category of db.categories) {
    const child = category.children.find((item) => item.id === id);
    if (child) {
      return { primary: category, secondary: child };
    }
  }
  return null;
}

function makeSessionNo(index) {
  return `TL${new Date().toISOString().slice(0, 10).replace(/-/g, "")}${String(index).padStart(4, "0")}`;
}

async function handleApi(req, res, parsedUrl) {
  const db = loadDb();
  const pathname = parsedUrl.pathname;
  const method = req.method.toUpperCase();

  if (method === "GET" && pathname === "/api/bootstrap") {
    return sendJson(res, 200, {
      consultants: db.consultants.map((item) => ({
        id: item.id,
        name: item.name,
        account: item.account,
        status: item.status
      })),
      categories: db.categories,
      productStats: db.products.reduce((acc, product) => {
        acc[product.line] = (acc[product.line] || 0) + 1;
        return acc;
      }, {}),
      adminAccount: { account: "admin" }
    });
  }

  if (method === "POST" && pathname === "/api/auth/register") {
    const body = await readJson(req);
    if (!body.phone || !body.password || !body.name) {
      return badRequest(res, "name、phone、password 为必填项");
    }
    const existed = db.members.find((item) => item.phone === body.phone);
    if (existed) {
      return badRequest(res, "手机号已注册");
    }
    const member = {
      id: nextId(db, "member", "member-"),
      name: body.name,
      phone: body.phone,
      password: body.password,
      gender: body.gender || "",
      birthday: body.birthday || "",
      createdAt: now(),
      role: "member"
    };
    db.members.push(member);
    addLog(db, "member.register", { memberId: member.id });
    saveDb(db);
    return sendJson(res, 201, { member });
  }

  if (method === "POST" && pathname === "/api/auth/login") {
    const body = await readJson(req);
    if (body.role === "member") {
      const member = db.members.find((item) => item.phone === body.phone && item.password === body.password);
      if (!member) {
        return badRequest(res, "会员账号或密码错误");
      }
      return sendJson(res, 200, { user: member });
    }
    if (body.role === "consultant") {
      const consultant = db.consultants.find((item) => item.account === body.account && item.password === body.password);
      if (!consultant) {
        return badRequest(res, "顾问账号或密码错误");
      }
      return sendJson(res, 200, { user: consultant });
    }
    if (body.role === "admin") {
      const admin = db.admins.find((item) => item.account === body.account && item.password === body.password);
      if (!admin) {
        return badRequest(res, "管理员账号或密码错误");
      }
      return sendJson(res, 200, { user: admin });
    }
    return badRequest(res, "不支持的角色类型");
  }

  let params = routeMatch(pathname, "/api/member/:memberId/dashboard");
  if (method === "GET" && params) {
    const member = db.members.find((item) => item.id === params.memberId);
    if (!member) {
      return notFound(res);
    }
    const sessions = db.sessions
      .filter((item) => item.memberId === member.id)
      .sort((a, b) => new Date(b.queuedAt) - new Date(a.queuedAt))
      .map((item) => getSessionBundle(db, item));
    return sendJson(res, 200, {
      member,
      sessions,
      pendingPayment: sessions.find((item) => item.payment && item.payment.status === "pending") || null
    });
  }

  if (method === "GET" && pathname === "/api/sessions/queue") {
    const queue = db.sessions
      .filter((item) => item.status === "queued" || item.status === "active")
      .sort((a, b) => new Date(a.queuedAt) - new Date(b.queuedAt))
      .map((item) => getSessionBundle(db, item));
    return sendJson(res, 200, { queue });
  }

  if (method === "POST" && pathname === "/api/sessions/apply") {
    const body = await readJson(req);
    const member = db.members.find((item) => item.id === body.memberId);
    if (!member) {
      return badRequest(res, "会员不存在");
    }
    const activeSession = db.sessions.find(
      (item) => item.memberId === member.id && (item.status === "queued" || item.status === "active" || item.status === "plan_ready")
    );
    if (activeSession) {
      return sendJson(res, 200, { session: getSessionBundle(db, activeSession), reused: true });
    }
    const session = {
      id: nextId(db, "session", "session-"),
      sessionNo: makeSessionNo(db.meta.nextIds.session),
      memberId: member.id,
      consultantId: null,
      status: "queued",
      queuedAt: now(),
      acceptedAt: null,
      endedAt: null,
      recordingStatus: "idle",
      planId: null,
      paymentId: null,
      fulfillmentId: null
    };
    db.sessions.push(session);
    addLog(db, "session.apply", { sessionId: session.id, memberId: member.id });
    saveDb(db);
    return sendJson(res, 201, { session: getSessionBundle(db, session) });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId");
  if (method === "GET" && params) {
    const session = db.sessions.find((item) => item.id === params.sessionId);
    if (!session) {
      return notFound(res);
    }
    return sendJson(res, 200, { session: getSessionBundle(db, session) });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId/accept");
  if (method === "POST" && params) {
    const body = await readJson(req);
    const session = db.sessions.find((item) => item.id === params.sessionId);
    if (!session) {
      return notFound(res);
    }
    const consultant = db.consultants.find((item) => item.id === body.consultantId);
    if (!consultant) {
      return badRequest(res, "顾问不存在");
    }
    session.consultantId = consultant.id;
    session.acceptedAt = now();
    session.status = "active";
    session.recordingStatus = "recording";
    consultant.status = "busy";
    addLog(db, "session.accept", { sessionId: session.id, consultantId: consultant.id });
    saveDb(db);
    return sendJson(res, 200, { session: getSessionBundle(db, session) });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId/end");
  if (method === "POST" && params) {
    const body = await readJson(req);
    const session = db.sessions.find((item) => item.id === params.sessionId);
    if (!session) {
      return notFound(res);
    }
    const consultant = db.consultants.find((item) => item.id === session.consultantId);
    if (body.consultantId && session.consultantId !== body.consultantId) {
      return badRequest(res, "当前顾问无权结束该会话");
    }
    session.endedAt = now();
    session.recordingStatus = db.mediaAssets.some((item) => item.sessionId === session.id && item.type === "recording")
      ? "completed"
      : "pending_upload";
    if (session.status === "active") {
      session.status = session.planId ? "plan_ready" : "completed";
    }
    if (consultant) {
      consultant.status = "available";
    }
    addLog(db, "session.end", { sessionId: session.id });
    saveDb(db);
    return sendJson(res, 200, { session: getSessionBundle(db, session) });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId/diagnosis");
  if (method === "POST" && params) {
    const body = await readJson(req);
    const session = db.sessions.find((item) => item.id === params.sessionId);
    if (!session) {
      return notFound(res);
    }
    const primary = db.categories.find((item) => item.id === body.primaryCategoryId);
    const secondaryMatched = findSecondaryCategory(db, body.secondaryCategoryId);
    if (!primary || !secondaryMatched || secondaryMatched.primary.id !== body.primaryCategoryId) {
      return badRequest(res, "调理分类选择无效");
    }

    let record = db.diagnosisRecords.find((item) => item.sessionId === session.id);
    if (!record) {
      record = {
        id: nextId(db, "diagnosis", "diagnosis-"),
        sessionId: session.id,
        primaryCategoryId: body.primaryCategoryId,
        secondaryCategoryId: body.secondaryCategoryId,
        extraSymptoms: body.extraSymptoms || "",
        otherIssues: body.otherIssues || "",
        consultantNotes: body.consultantNotes || "",
        updatedAt: now()
      };
      db.diagnosisRecords.push(record);
    } else {
      record.primaryCategoryId = body.primaryCategoryId;
      record.secondaryCategoryId = body.secondaryCategoryId;
      record.extraSymptoms = body.extraSymptoms || "";
      record.otherIssues = body.otherIssues || "";
      record.consultantNotes = body.consultantNotes || "";
      record.updatedAt = now();
    }
    addLog(db, "diagnosis.save", { sessionId: session.id, diagnosisId: record.id });
    saveDb(db);
    return sendJson(res, 200, { diagnosis: record });
  }

  if (method === "GET" && pathname === "/api/products") {
    const query = (parsedUrl.query.query || "").toString().trim();
    const line = (parsedUrl.query.line || "").toString().trim();
    const tag = (parsedUrl.query.tag || "").toString().trim();
    const products = db.products.filter((item) => {
      if (!item.active) {
        return false;
      }
      if (line && item.line !== line) {
        return false;
      }
      if (tag && !item.tags.includes(tag)) {
        return false;
      }
      if (query) {
        const haystack = `${item.name} ${item.sku} ${item.tags.join(" ")} ${item.line}`;
        return haystack.includes(query);
      }
      return true;
    });
    return sendJson(res, 200, { products: products.slice(0, 50) });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId/plan");
  if (method === "POST" && params) {
    const body = await readJson(req);
    const session = db.sessions.find((item) => item.id === params.sessionId);
    if (!session) {
      return notFound(res);
    }
    if (!Array.isArray(body.planItems) || body.planItems.length === 0) {
      return badRequest(res, "请至少选择一个推荐商品");
    }
    const days = Number(body.days);
    if (!Number.isFinite(days) || days <= 0) {
      return badRequest(res, "服用天数必须大于 0");
    }

    const planItems = body.planItems.map((item) => {
      const product = db.products.find((productItem) => productItem.id === item.productId);
      if (!product) {
        throw new Error(`商品不存在: ${item.productId}`);
      }
      const quantity = Math.max(1, Number(item.quantity || 1));
      return {
        productId: product.id,
        productName: product.name,
        sku: product.sku,
        line: product.line,
        unitPrice: product.price,
        quantity,
        subtotal: currency(product.price * quantity)
      };
    });
    const totalPrice = currency(planItems.reduce((sum, item) => sum + item.subtotal, 0));
    const dailyPrice = currency(totalPrice / days);

    let plan = db.therapyPlans.find((item) => item.sessionId === session.id);
    if (!plan) {
      plan = {
        id: nextId(db, "plan", "plan-"),
        sessionId: session.id,
        planItems,
        dailyPrice,
        days,
        totalPrice,
        precautions: body.precautions || "",
        paymentDeadline: body.paymentDeadline || now(),
        createdAt: now()
      };
      db.therapyPlans.push(plan);
    } else {
      plan.planItems = planItems;
      plan.dailyPrice = dailyPrice;
      plan.days = days;
      plan.totalPrice = totalPrice;
      plan.precautions = body.precautions || "";
      plan.paymentDeadline = body.paymentDeadline || now();
      plan.updatedAt = now();
    }

    let payment = db.paymentOrders.find((item) => item.sessionId === session.id);
    if (!payment) {
      payment = {
        id: nextId(db, "payment", "payment-"),
        sessionId: session.id,
        memberId: session.memberId,
        planId: plan.id,
        amount: totalPrice,
        status: "pending",
        createdAt: now(),
        paidAt: null
      };
      db.paymentOrders.push(payment);
    } else {
      payment.amount = totalPrice;
      payment.planId = plan.id;
      payment.status = payment.status === "paid" ? "paid" : "pending";
    }

    session.planId = plan.id;
    session.paymentId = payment.id;
    if (session.status === "completed") {
      session.status = "plan_ready";
    }

    addLog(db, "plan.submit", { sessionId: session.id, planId: plan.id, paymentId: payment.id });
    saveDb(db);
    return sendJson(res, 200, { plan, payment });
  }

  params = routeMatch(pathname, "/api/payments/:paymentId/pay");
  if (method === "POST" && params) {
    const body = await readJson(req);
    const payment = db.paymentOrders.find((item) => item.id === params.paymentId);
    if (!payment) {
      return notFound(res);
    }
    if (payment.memberId !== body.memberId) {
      return badRequest(res, "当前会员无法支付该订单");
    }
    payment.status = "paid";
    payment.paidAt = now();
    let fulfillment = db.fulfillmentOrders.find((item) => item.sessionId === payment.sessionId);
    if (!fulfillment) {
      fulfillment = {
        id: nextId(db, "fulfillment", "fulfillment-"),
        sessionId: payment.sessionId,
        paymentId: payment.id,
        memberId: payment.memberId,
        status: "paid_pending_ship",
        carrier: "",
        trackingNo: "",
        shippedAt: null,
        deliveredAt: null,
        createdAt: now()
      };
      db.fulfillmentOrders.push(fulfillment);
    }
    const session = db.sessions.find((item) => item.id === payment.sessionId);
    if (session) {
      session.fulfillmentId = fulfillment.id;
      session.status = "paid";
    }
    addLog(db, "payment.paid", { paymentId: payment.id, fulfillmentId: fulfillment.id });
    saveDb(db);
    return sendJson(res, 200, { payment, fulfillment });
  }

  params = routeMatch(pathname, "/api/fulfillment/:fulfillmentId/ship");
  if (method === "POST" && params) {
    const body = await readJson(req);
    const fulfillment = db.fulfillmentOrders.find((item) => item.id === params.fulfillmentId);
    if (!fulfillment) {
      return notFound(res);
    }
    fulfillment.status = "shipped";
    fulfillment.carrier = body.carrier || "顺丰";
    fulfillment.trackingNo = body.trackingNo || `SF${Date.now()}`;
    fulfillment.shippedAt = now();
    addLog(db, "fulfillment.ship", { fulfillmentId: fulfillment.id });
    saveDb(db);
    return sendJson(res, 200, { fulfillment });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId/assets");
  if (method === "GET" && params) {
    const assets = db.mediaAssets.filter((item) => item.sessionId === params.sessionId);
    return sendJson(res, 200, { mediaAssets: assets });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId/assets");
  if (method === "POST" && params) {
    const body = await readJson(req);
    const session = db.sessions.find((item) => item.id === params.sessionId);
    if (!session) {
      return notFound(res);
    }
    if (!body.dataUrl || !body.type) {
      return badRequest(res, "缺少文件内容或类型");
    }
    const parsed = parseBodyDataUrl(body.dataUrl);
    const extension = body.type === "recording" ? "webm" : "png";
    const fileName = `${session.id}-${Date.now()}-${body.type}.${extension}`;
    const absPath = writeAssetFile(assetDir, fileName, parsed.buffer);
    const mediaAsset = {
      id: nextId(db, "media", "media-"),
      sessionId: session.id,
      type: body.type,
      storageUrl: `/storage/assets/${fileName}`,
      capturedAt: now(),
      operatorId: body.operatorId || "system",
      filePath: absPath
    };
    db.mediaAssets.push(mediaAsset);
    if (body.type === "recording") {
      session.recordingStatus = "completed";
    }
    addLog(db, "media.upload", { sessionId: session.id, mediaId: mediaAsset.id, type: body.type });
    saveDb(db);
    return sendJson(res, 201, { mediaAsset });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId/signaling");
  if (method === "POST" && params) {
    const body = await readJson(req);
    const session = db.sessions.find((item) => item.id === params.sessionId);
    if (!session) {
      return notFound(res);
    }
    const message = {
      id: nextId(db, "signal", "signal-"),
      seq: db.signalMessages.length + 1,
      sessionId: session.id,
      fromRole: body.fromRole,
      toRole: body.toRole,
      type: body.type,
      payload: body.payload || {},
      createdAt: now()
    };
    db.signalMessages.push(message);
    saveDb(db);
    return sendJson(res, 201, { message });
  }

  params = routeMatch(pathname, "/api/sessions/:sessionId/signaling");
  if (method === "GET" && params) {
    const role = String(parsedUrl.query.role || "");
    const afterSeq = Number(parsedUrl.query.afterSeq || 0);
    const messages = db.signalMessages.filter(
      (item) => item.sessionId === params.sessionId && item.toRole === role && item.seq > afterSeq
    );
    return sendJson(res, 200, { messages });
  }

  if (method === "GET" && pathname === "/api/admin/dashboard") {
    const query = String(parsedUrl.query.query || "").trim();
    const stats = {
      members: db.members.length,
      queuedSessions: db.sessions.filter((item) => item.status === "queued").length,
      activeSessions: db.sessions.filter((item) => item.status === "active").length,
      pendingPayments: db.paymentOrders.filter((item) => item.status === "pending").length,
      pendingShipments: db.fulfillmentOrders.filter((item) => item.status === "paid_pending_ship").length,
      recordings: db.mediaAssets.filter((item) => item.type === "recording").length,
      screenshots: db.mediaAssets.filter((item) => item.type === "screenshot").length
    };
    const members = db.members.filter((item) => {
      if (!query) {
        return true;
      }
      return `${item.name} ${item.phone}`.includes(query);
    });
    const sessions = db.sessions
      .filter((item) => {
        if (!query) {
          return true;
        }
        const member = db.members.find((memberItem) => memberItem.id === item.memberId);
        const consultant = db.consultants.find((consultantItem) => consultantItem.id === item.consultantId);
        const text = `${item.sessionNo} ${(member && member.name) || ""} ${(consultant && consultant.name) || ""}`;
        return text.includes(query);
      })
      .map((item) => getSessionBundle(db, item))
      .slice(0, 30);
    const payments = db.paymentOrders.slice(-20).reverse();
    return sendJson(res, 200, { stats, members, sessions, payments, categories: db.categories });
  }

  params = routeMatch(pathname, "/api/admin/member-profile/:memberId");
  if (method === "GET" && params) {
    const member = db.members.find((item) => item.id === params.memberId);
    if (!member) {
      return notFound(res);
    }
    const sessions = db.sessions
      .filter((item) => item.memberId === member.id)
      .map((item) => getSessionBundle(db, item))
      .sort((a, b) => new Date(b.queuedAt) - new Date(a.queuedAt));
    return sendJson(res, 200, { member, sessions });
  }

  return false;
}

function createServer() {
  return http.createServer(async (req, res) => {
    try {
      const parsedUrl = url.parse(req.url, true);
      if (parsedUrl.pathname.startsWith("/api/")) {
        const handled = await handleApi(req, res, parsedUrl);
        if (handled !== false) {
          return;
        }
      }

      if (parsedUrl.pathname.startsWith("/storage/")) {
        const filePath = sanitizeStoragePath(parsedUrl.pathname);
        if (!filePath) {
          return notFound(res);
        }
        return serveFile(filePath, res);
      }

      if (parsedUrl.pathname === "/" || parsedUrl.pathname === "") {
        return sendText(
          res,
          200,
          "<html><body style='font-family:sans-serif;padding:24px'><h1>食疗养生平台一期原型</h1><p><a href='/member'>用户端</a> | <a href='/consultant'>顾问端</a> | <a href='/admin'>管理后台</a></p></body></html>",
          "text/html"
        );
      }

      const routeMap = {
        "/member": "/member/index.html",
        "/consultant": "/consultant/index.html",
        "/admin": "/admin/index.html"
      };
      const finalPath = routeMap[parsedUrl.pathname] || parsedUrl.pathname;
      const filePath = sanitizePublicPath(finalPath);
      if (!filePath) {
        return notFound(res);
      }
      return serveFile(filePath, res);
    } catch (error) {
      const message = error && error.message ? error.message : "UNKNOWN_ERROR";
      const status = message === "INVALID_JSON" || message === "INVALID_DATA_URL" ? 400 : 500;
      return sendJson(res, status, { error: message });
    }
  });
}

if (require.main === module) {
  const port = Number(process.env.PORT || 3000);
  createServer().listen(port, () => {
    console.log(`食疗养生平台原型已启动：http://localhost:${port}`);
  });
}

module.exports = {
  createServer
};
