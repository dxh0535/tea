"use strict";

const fs = require("fs");
const path = require("path");
const { createSeedData } = require("./seed");
const { canUseMssql, loadStateJson, saveStateJson } = require("./mssqlStore");

const storageDir = path.join(__dirname, "..", "storage");
const dbPath = path.join(storageDir, "db.json");
let resolvedProvider = null;

function ensureStorage() {
  fs.mkdirSync(storageDir, { recursive: true });
  fs.mkdirSync(path.join(storageDir, "assets"), { recursive: true });
}

function resolveProvider() {
  if (process.env.TEA_DB_PROVIDER === "file") {
    resolvedProvider = "file";
    return resolvedProvider;
  }
  if (process.env.TEA_DB_PROVIDER === "mssql") {
    resolvedProvider = "mssql";
    return resolvedProvider;
  }
  if (resolvedProvider) {
    return resolvedProvider;
  }
  resolvedProvider = canUseMssql() ? "mssql" : "file";
  return resolvedProvider;
}

function loadDb() {
  ensureStorage();
  if (resolveProvider() === "mssql") {
    const raw = loadStateJson();
    if (!raw) {
      const seed = createSeedData();
      saveDb(seed);
      return seed;
    }
    return JSON.parse(raw);
  }
  if (!fs.existsSync(dbPath)) {
    const seed = createSeedData();
    saveDb(seed);
    return seed;
  }
  return JSON.parse(fs.readFileSync(dbPath, "utf8"));
}

function saveDb(db) {
  ensureStorage();
  if (resolveProvider() === "mssql") {
    saveStateJson(JSON.stringify(db, null, 2));
    return;
  }
  fs.writeFileSync(dbPath, JSON.stringify(db, null, 2), "utf8");
}

function nextId(db, key, prefix) {
  const value = db.meta.nextIds[key];
  db.meta.nextIds[key] += 1;
  return `${prefix}${value}`;
}

module.exports = {
  loadDb,
  saveDb,
  nextId,
  dbPath,
  resolveProvider
};
