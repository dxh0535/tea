"use strict";

const fs = require("fs");
const path = require("path");

function now() {
  return new Date().toISOString();
}

function sendJson(res, statusCode, payload) {
  res.writeHead(statusCode, {
    "Content-Type": "application/json; charset=utf-8"
  });
  res.end(JSON.stringify(payload));
}

function sendText(res, statusCode, payload, contentType) {
  res.writeHead(statusCode, {
    "Content-Type": `${contentType || "text/plain"}; charset=utf-8`
  });
  res.end(payload);
}

function notFound(res) {
  sendJson(res, 404, { error: "NOT_FOUND" });
}

function badRequest(res, message) {
  sendJson(res, 400, { error: "BAD_REQUEST", message });
}

function readJson(req, maxSize) {
  return new Promise((resolve, reject) => {
    const limit = maxSize || 1024 * 1024 * 50;
    let size = 0;
    let raw = "";

    req.on("data", (chunk) => {
      size += chunk.length;
      if (size > limit) {
        reject(new Error("REQUEST_TOO_LARGE"));
        req.destroy();
        return;
      }
      raw += chunk.toString("utf8");
    });

    req.on("end", () => {
      if (!raw) {
        resolve({});
        return;
      }
      try {
        resolve(JSON.parse(raw));
      } catch (_error) {
        reject(new Error("INVALID_JSON"));
      }
    });

    req.on("error", reject);
  });
}

function parseBodyDataUrl(dataUrl) {
  const match = /^data:(.+);base64,(.+)$/.exec(dataUrl || "");
  if (!match) {
    throw new Error("INVALID_DATA_URL");
  }
  return {
    mimeType: match[1],
    buffer: Buffer.from(match[2], "base64")
  };
}

function writeAssetFile(baseDir, fileName, buffer) {
  fs.mkdirSync(baseDir, { recursive: true });
  const finalPath = path.join(baseDir, fileName);
  fs.writeFileSync(finalPath, buffer);
  return finalPath;
}

function serveFile(filePath, res) {
  if (!fs.existsSync(filePath)) {
    notFound(res);
    return;
  }

  const ext = path.extname(filePath).toLowerCase();
  const contentTypeMap = {
    ".html": "text/html",
    ".js": "text/javascript",
    ".css": "text/css",
    ".json": "application/json",
    ".png": "image/png",
    ".jpg": "image/jpeg",
    ".jpeg": "image/jpeg",
    ".webm": "video/webm"
  };

  res.writeHead(200, {
    "Content-Type": `${contentTypeMap[ext] || "application/octet-stream"}; charset=utf-8`
  });
  fs.createReadStream(filePath).pipe(res);
}

function routeMatch(pathname, pattern) {
  const pathParts = pathname.split("/").filter(Boolean);
  const patternParts = pattern.split("/").filter(Boolean);

  if (pathParts.length !== patternParts.length) {
    return null;
  }

  const params = {};
  for (let index = 0; index < patternParts.length; index += 1) {
    const currentPattern = patternParts[index];
    const currentValue = pathParts[index];
    if (currentPattern.startsWith(":")) {
      params[currentPattern.slice(1)] = decodeURIComponent(currentValue);
    } else if (currentPattern !== currentValue) {
      return null;
    }
  }

  return params;
}

function currency(value) {
  return Number(value.toFixed(2));
}

module.exports = {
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
};
