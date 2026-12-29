// Generates the contributor tables in README.md / README.CN.md and the donor table
// in docs/SPONSORS.md from the CSV assets bundled with the app.
//
// Usage:
//   node tools/contributors/generate.mjs          # rewrite the generated blocks
//   node tools/contributors/generate.mjs --check  # fail if the files are stale
//
// The CSV files are the single source of truth:
//   src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3/Assets/Data/Contributors.csv
//   src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3/Assets/Data/Donors.csv

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(scriptDir, "../..");
const assetsDir = path.join(
  repoRoot,
  "src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3/Assets/Data",
);
const config = JSON.parse(fs.readFileSync(path.join(scriptDir, "config.json"), "utf8"));
const checkOnly = process.argv.includes("--check");
const badgeOrder = ["C", "I", "Q", "D"];

const contributors = loadContributors();
const donors = loadDonors();

const coreNames = new Set(config.coreMaintainers.map((name) => name.toLowerCase()));
const coreContributors = [];
const otherContributors = [];

for (const contributor of contributors) {
  if (coreNames.has(contributor.name.toLowerCase())) coreContributors.push(contributor);
  else otherContributors.push(contributor);
}

for (const required of config.coreMaintainers) {
  if (!coreContributors.some((c) => c.name.toLowerCase() === required.toLowerCase())) {
    fail(`core maintainer "${required}" is not present in Contributors.csv`);
  }
}

coreContributors.sort(
  (a, b) => nameIndex(a.name) - nameIndex(b.name),
);
otherContributors.sort((a, b) => compare(a.name, b.name));

const targets = [
  {
    file: "README.md",
    language: "en",
    blocks: [
      ["<!-- contributors-core:start -->", "<!-- contributors-core:end -->", buildCoreRows("en")],
      ["<!-- contributors:start -->", "<!-- contributors:end -->", buildContributorRows("en")],
    ],
  },
  {
    file: "README.CN.md",
    language: "zh",
    blocks: [
      ["<!-- contributors-core:start -->", "<!-- contributors-core:end -->", buildCoreRows("zh")],
      ["<!-- contributors:start -->", "<!-- contributors:end -->", buildContributorRows("zh")],
    ],
  },
  {
    file: "docs/SPONSORS.md",
    blocks: [["<!-- donors:start -->", "<!-- donors:end -->", buildDonorRows()]],
  },
];

let changed = 0;
for (const target of targets) {
  const filePath = path.join(repoRoot, target.file);
  let text = fs.readFileSync(filePath, "utf8");
  const eol = text.includes("\r\n") ? "\r\n" : "\n";

  for (const [startMarker, endMarker, content] of target.blocks) {
    text = replaceBlock(text, startMarker, endMarker, content, eol, target.file);
  }

  const current = fs.readFileSync(filePath, "utf8");
  if (text === current) continue;

  changed++;
  if (checkOnly) {
    fail(`${target.file} is out of date. Run: node tools/contributors/generate.mjs`);
  }

  fs.writeFileSync(filePath, text, "utf8");
  console.log(`updated ${target.file}`);
}

console.log(
  checkOnly
    ? `contributor lists are up to date (${contributors.length} contributors, ${donors.length} donors)`
    : `done (${changed} file(s) updated)`,
);

// ---------------------------------------------------------------------------

function nameIndex(name) {
  const index = config.coreMaintainers.findIndex(
    (item) => item.toLowerCase() === name.toLowerCase(),
  );
  return index < 0 ? Number.MAX_SAFE_INTEGER : index;
}

function buildCoreRows(language) {
  const header =
    language === "zh"
      ? ["| 维护者 | 角色 / 贡献 |", "| :--- | :--- |"]
      : ["| Maintainer | Roles |", "| :--- | :--- |"];

  const rows = coreContributors.map((contributor) => {
    const codes = badgeCodes(contributor);
    const role = config.coreMaintainerRole[language] ?? config.coreMaintainerRole.en;
    const suffix = codes.length ? ` (${codes.join(" ")})` : "";
    return `| ${emphasize(contributor.link, contributor.name)} | ${role}${suffix} |`;
  });

  return [...header, ...rows].join("\n");
}

function buildContributorRows(language) {
  const header =
    language === "zh"
      ? ["| 贡献者 | 贡献类型 |", "| :--- | :--- |"]
      : ["| Contributor | Contributions |", "| :--- | :--- |"];

  const rows = otherContributors.map((contributor) => {
    const codes = badgeCodes(contributor);
    return `| ${linkOrName(contributor.link, contributor.name)} | ${codes.join(" ")} |`;
  });

  return [...header, ...rows].join("\n");
}

function buildDonorRows() {
  if (donors.length === 0) return "";

  const lines = [];
  const first = donors.slice(0, 3);
  lines.push("    <tr>");
  lines.push("      <td></td>");
  for (const donor of first) lines.push(donorCell(donor));
  lines.push("    </tr>");

  for (let index = 3; index < donors.length; index += 4) {
    lines.push("    <tr>");
    for (const donor of donors.slice(index, index + 4)) lines.push(donorCell(donor));
    lines.push("    </tr>");
  }

  return lines.join("\n");
}

function donorCell(donor) {
  return `      <td>${escapeHtml(donor.date)} ${escapeHtml(donor.name)}</td>`;
}

function badgeCodes(contributor) {
  const present = new Set();
  for (const char of Array.from(contributor.badges)) {
    if (!char.trim()) continue;
    const code = config.badgeCodes[char];
    if (!code) {
      fail(`unmapped badge "${char}" (U+${char.codePointAt(0).toString(16)}) on ${contributor.name}`);
    }
    present.add(code);
  }

  return badgeOrder.filter((code) => present.has(code)).map((code) => `\`${code}\``);
}

function linkOrName(url, name) {
  return isUrl(url) ? `[${escapeMarkdown(name)}](${url})` : escapeMarkdown(name);
}

function emphasize(url, name) {
  return `**${linkOrName(url, name)}**`;
}

function isUrl(value) {
  return /^https?:\/\//i.test(value);
}

function escapeMarkdown(value) {
  return value.replace(/\|/g, "\\|");
}

function escapeHtml(value) {
  return value
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

function replaceBlock(text, startMarker, endMarker, content, eol, file) {
  const start = text.indexOf(startMarker);
  if (start < 0) fail(`${file}: missing marker ${startMarker}`);

  const end = text.indexOf(endMarker, start + startMarker.length);
  if (end < 0) fail(`${file}: missing marker ${endMarker}`);

  let endLineStart = end;
  while (
    endLineStart > 0 &&
    (text[endLineStart - 1] === " " || text[endLineStart - 1] === "\t")
  ) {
    endLineStart--;
  }

  const normalized = content.replace(/\n/g, eol);
  return (
    text.slice(0, start + startMarker.length) +
    eol +
    normalized +
    eol +
    text.slice(endLineStart)
  );
}

function loadContributors() {
  const rows = parseCsv(readAsset("Contributors.csv"));
  if (!rows.length) fail("Contributors.csv is empty");

  const header = rows.shift().map((value) => value.trim().toLowerCase());
  const nameIndex = header.indexOf("header");
  const badgesIndex = header.indexOf("badges");
  const descriptionIndex = header.indexOf("description");
  if (nameIndex < 0 || badgesIndex < 0 || descriptionIndex < 0) {
    fail("Contributors.csv must contain Header, Badges and Description columns");
  }

  return rows
    .map((row) => ({
      name: (row[nameIndex] ?? "").trim(),
      badges: (row[badgesIndex] ?? "").trim(),
      link: (row[descriptionIndex] ?? "").trim(),
    }))
    .filter((contributor) => contributor.name.length > 0);
}

function loadDonors() {
  const rows = parseCsv(readAsset("Donors.csv"));
  if (!rows.length) fail("Donors.csv is empty");

  const header = rows.shift().map((value) => value.trim().toLowerCase());
  const dateIndex = header.indexOf("date");
  const nameIndex = header.indexOf("patronname");
  if (dateIndex < 0 || nameIndex < 0) {
    fail("Donors.csv must contain Date and PatronName columns");
  }

  return rows
    .map((row) => ({
      date: (row[dateIndex] ?? "").trim(),
      name: (row[nameIndex] ?? "").trim(),
    }))
    .filter((donor) => donor.date.length > 0 || donor.name.length > 0);
}

function readAsset(name) {
  return fs.readFileSync(path.join(assetsDir, name), "utf8").replace(/^\uFEFF/, "");
}

// RFC 4180 CSV parser: quotes, escaped quotes and commas inside quoted fields.
function parseCsv(text) {
  const rows = [];
  let row = [];
  let field = "";
  let inQuotes = false;

  for (let index = 0; index < text.length; index++) {
    const char = text[index];

    if (inQuotes) {
      if (char === '"') {
        if (text[index + 1] === '"') {
          field += '"';
          index++;
        } else {
          inQuotes = false;
        }
      } else {
        field += char;
      }
      continue;
    }

    if (char === '"') {
      inQuotes = true;
    } else if (char === ",") {
      row.push(field);
      field = "";
    } else if (char === "\n" || char === "\r") {
      if (char === "\r" && text[index + 1] === "\n") index++;
      row.push(field);
      field = "";
      if (row.length > 1 || row[0] !== "") rows.push(row);
      row = [];
    } else {
      field += char;
    }
  }

  if (field !== "" || row.length > 0) {
    row.push(field);
    if (row.length > 1 || row[0] !== "") rows.push(row);
  }

  return rows;
}

function compare(a, b) {
  return a.localeCompare(b, "en", { sensitivity: "base" });
}

function fail(message) {
  console.error(`error: ${message}`);
  process.exit(1);
}
