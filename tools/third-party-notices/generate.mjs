// Generates THIRD-PARTY-NOTICES.md from the NuGet dependency graph of the WinUI3
// application project. Run after a restore, whenever NuGet dependencies change.
//
// Usage:
//   node tools/third-party-notices/generate.mjs [--assets <project.assets.json>] [--check] [--strict]
//
// The generated file is shipped with the MSIX and the release zip next to LICENSE.

import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(scriptDir, "../..");
const defaultAssets = path.join(
  repoRoot,
  "src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3/obj/project.assets.json",
);
const outputPath = path.join(repoRoot, "THIRD-PARTY-NOTICES.md");
const jsonOutputPath = path.join(repoRoot, "THIRD-PARTY-NOTICES.json");
const canonicalTextsDir = path.join(scriptDir, "license-texts");
const overridesPath = path.join(scriptDir, "overrides.json");
const nugetCache =
  process.env.NUGET_PACKAGES || path.join(os.homedir(), ".nuget", "packages");

const args = process.argv.slice(2);
const assetPath = readOption("--assets") ?? defaultAssets;
const checkOnly = args.includes("--check");
const strict = args.includes("--strict");

const canonicalLicenseFiles = new Map([
  ["MIT", "MIT.txt"],
  ["Apache-2.0", "Apache-2.0.txt"],
  ["LGPL-2.1-only", "LGPL-2.1-only.txt"],
  ["LGPL-2.1-or-later", "LGPL-2.1-only.txt"],
  ["LGPL-3.0-only", "LGPL-3.0-only.txt"],
  ["LGPL-3.0-or-later", "LGPL-3.0-only.txt"],
  ["Zlib", "Zlib.txt"],
  ["MPL-1.1", "MPL-1.1.txt"],
]);

const warnings = [];
const overrides = readOverrides();

if (!fs.existsSync(assetPath)) {
  fail(
    `NuGet assets not found: ${assetPath}\n` +
      "Restore the WinUI3 project first (dotnet restore or a normal build).",
  );
}

const assets = JSON.parse(fs.readFileSync(assetPath, "utf8"));
const packages = Object.entries(assets.libraries ?? {})
  .filter(([, meta]) => meta.type === "package")
  .map(([key]) => splitPackageKey(key))
  .sort((a, b) => compare(a.id, b.id) || compare(a.version, b.version));

const sections = new Map();
const urlReferences = new Map();
const unresolved = [];

for (const pkg of packages) {
  const metadata = readPackageMetadata(pkg);
  pkg.metadata = metadata;

  const override = overrides.get(pkg.id.toLowerCase());
  if (override?.license) {
    pkg.licenseLabel = override.license;
    pkg.copyright = override.copyright ?? metadata.copyright ?? metadata.authors ?? "";
    pkg.note = override.note;
    addExpressionTexts(override.license, pkg);
    continue;
  }

  if (override?.licenseUrl) {
    pkg.licenseLabel = "See license reference";
    pkg.copyright = override.copyright ?? metadata.copyright ?? metadata.authors ?? "";
    addUrlReference(override.licenseUrl, pkg, override.note);
    continue;
  }

  if (metadata.licenseType === "expression" && metadata.licenseValue) {
    pkg.licenseLabel = metadata.licenseValue;
    pkg.copyright = metadata.copyright || `Authors: ${metadata.authors || "unknown"}`;
    addExpressionTexts(metadata.licenseValue, pkg);
    continue;
  }

  if (metadata.licenseType === "file" && metadata.licenseValue) {
    const file = findLicenseFile(metadata.dir, metadata.licenseValue);
    if (file) {
      pkg.licenseLabel = `File: ${path.basename(file)}`;
      pkg.copyright = metadata.copyright || `Authors: ${metadata.authors || "unknown"}`;
      addTextSection(
        `file:${hash(fs.readFileSync(file))}`,
        `Package-provided license: ${path.basename(file)}`,
        fs.readFileSync(file, "utf8"),
        pkg,
      );
      continue;
    }

    warnings.push(
      `${pkg.id} ${pkg.version}: declared license file "${metadata.licenseValue}" was not found in the package.`,
    );
  }

  if (metadata.licenseUrl && !metadata.licenseUrl.includes("deprecateLicenseUrl")) {
    pkg.licenseLabel = "See license reference";
    pkg.copyright = metadata.copyright || `Authors: ${metadata.authors || "unknown"}`;
    addUrlReference(metadata.licenseUrl, pkg);
    continue;
  }

  pkg.licenseLabel = "Not declared";
  pkg.copyright = metadata.copyright || `Authors: ${metadata.authors || "unknown"}`;
  unresolved.push(`${pkg.id} ${pkg.version}`);
}

// The FFmpeg NuGet package ships the license texts of every library baked into
// its binaries (FFmpeg, dav1d, libxml2, OpenSSL, zlib, ...). Include them verbatim.
for (const pkg of packages.filter((p) => p.id === "FFmpegInteropX.Desktop.FFmpeg")) {
  const licenseDir = path.join(pkg.metadata.dir, "licenses");
  if (!fs.existsSync(licenseDir)) {
    warnings.push(`${pkg.id} ${pkg.version}: licenses folder not found.`);
    continue;
  }

  for (const file of fs.readdirSync(licenseDir).sort()) {
    if (!file.toLowerCase().endsWith(".txt")) continue;
    const filePath = path.join(licenseDir, file);
    addTextSection(
      `ffmpeg:${file}`,
      `FFmpeg build license: ${file}`,
      fs.readFileSync(filePath, "utf8"),
      pkg,
    );
  }
}

const content = buildDocument();
const jsonContent = buildJsonDocument();

for (const warning of warnings) console.warn(`warning: ${warning}`);
if (unresolved.length) {
  console.warn(`warning: packages without license metadata: ${unresolved.join(", ")}`);
}

if (strict && (warnings.length || unresolved.length)) {
  fail("strict mode: unresolved licenses must be mapped in tools/third-party-notices/overrides.json");
}

if (checkOnly) {
  const current = fs.existsSync(outputPath) ? fs.readFileSync(outputPath, "utf8") : null;
  if (current !== content) {
    fail(
      `${path.relative(repoRoot, outputPath)} is out of date. Run: node tools/third-party-notices/generate.mjs`,
    );
  }

  const currentJson = fs.existsSync(jsonOutputPath)
    ? fs.readFileSync(jsonOutputPath, "utf8")
    : null;
  if (currentJson !== jsonContent) {
    fail(
      `${path.relative(repoRoot, jsonOutputPath)} is out of date. Run: node tools/third-party-notices/generate.mjs`,
    );
  }

  console.log(`third-party notices are up to date (${packages.length} packages)`);
  process.exit(0);
}

fs.writeFileSync(outputPath, content, "utf8");
fs.writeFileSync(jsonOutputPath, jsonContent, "utf8");
console.log(
  `wrote ${path.relative(repoRoot, outputPath)} and ${path.relative(repoRoot, jsonOutputPath)} ` +
    `(${packages.length} packages, ${(content.length / 1024).toFixed(0)} KiB)`,
);

// ---------------------------------------------------------------------------

function splitPackageKey(key) {
  const separator = key.indexOf("/");
  return { id: key.slice(0, separator), version: key.slice(separator + 1) };
}

function readOption(name) {
  const index = args.indexOf(name);
  return index >= 0 ? args[index + 1] : undefined;
}

function readOverrides() {
  if (!fs.existsSync(overridesPath)) return new Map();
  const raw = JSON.parse(fs.readFileSync(overridesPath, "utf8"));
  return new Map(Object.entries(raw).map(([id, value]) => [id.toLowerCase(), value]));
}

function readPackageMetadata(pkg) {
  const dir = path.join(nugetCache, pkg.id.toLowerCase(), pkg.version);
  const metadata = { dir };
  if (!fs.existsSync(dir)) {
    warnings.push(`${pkg.id} ${pkg.version}: package folder not found in the NuGet cache.`);
    return metadata;
  }

  const nuspec = fs
    .readdirSync(dir)
    .find((file) => file.toLowerCase().endsWith(".nuspec"));
  if (!nuspec) {
    warnings.push(`${pkg.id} ${pkg.version}: nuspec not found.`);
    return metadata;
  }

  const xml = fs.readFileSync(path.join(dir, nuspec), "utf8");
  const license = xml.match(/<license\s+type="([^"]+)"[^>]*>([^<]*)<\/license>/i);
  if (license) {
    metadata.licenseType = license[1].trim().toLowerCase();
    metadata.licenseValue = decodeXml(license[2].trim());
  }

  metadata.licenseUrl = decodeXml(match(xml, /<licenseUrl>([^<]+)<\/licenseUrl>/i));
  metadata.projectUrl = decodeXml(match(xml, /<projectUrl>([^<]+)<\/projectUrl>/i));
  metadata.authors = decodeXml(match(xml, /<authors>([^<]*)<\/authors>/i));
  metadata.copyright = decodeXml(match(xml, /<copyright>([^<]*)<\/copyright>/i));
  return metadata;
}

function findLicenseFile(dir, declaredName) {
  const direct = path.join(dir, declaredName);
  if (fs.existsSync(direct)) return direct;

  const stack = [dir];
  while (stack.length) {
    const current = stack.pop();
    for (const entry of fs.readdirSync(current, { withFileTypes: true })) {
      if (entry.name === "lib" || entry.name === "runtimes" || entry.name === "build") continue;
      const full = path.join(current, entry.name);
      if (entry.isDirectory()) {
        stack.push(full);
      } else if (entry.name.toLowerCase() === path.basename(declaredName).toLowerCase()) {
        return full;
      }
    }
  }

  return null;
}

function addExpressionTexts(expression, pkg) {
  for (const part of splitExpression(expression)) {
    const canonicalFile = canonicalLicenseFiles.get(part);
    if (!canonicalFile) {
      warnings.push(`${pkg.id} ${pkg.version}: unknown license identifier "${part}".`);
      continue;
    }

    const filePath = path.join(canonicalTextsDir, canonicalFile);
    const title = canonicalFile.replace(/\.txt$/, "");
    addTextSection(
      `spdx:${canonicalFile}`,
      `License text: ${title}`,
      fs.readFileSync(filePath, "utf8"),
      pkg,
    );
  }
}

function splitExpression(expression) {
  return expression
    .split(/\s+(?:AND|OR)\s+/i)
    .map((part) => part.trim())
    .filter(Boolean);
}

function addTextSection(key, title, text, pkg) {
  const existing = sections.get(key);
  if (existing) {
    existing.packages.add(pkg.id);
    return;
  }

  sections.set(key, {
    title,
    text: normalizeText(text),
    packages: new Set([pkg.id]),
  });
}

function addUrlReference(url, pkg, note) {
  const existing = urlReferences.get(url) ?? { packages: new Set(), note };
  existing.packages.add(pkg.id);
  urlReferences.set(url, existing);
}

function buildDocument() {
  const lines = [];
  lines.push("# Third-Party Notices", "");
  lines.push(
    "BetterLyrics is distributed under the GNU General Public License v3.0; see LICENSE.",
    "",
    "Corresponding source code: https://github.com/jayfunc/BetterLyrics",
    "",
    "This file is generated by `tools/third-party-notices/generate.mjs` from the NuGet",
    "dependency graph of `BetterLyrics.WinUI3`. Do not edit it manually.",
    "",
    "NDI® is a registered trademark of Vizrt NDI AB. The NDI runtime is not bundled",
    "with BetterLyrics; it is installed separately by the user.",
    "",
    "## Packages",
    "",
    "| Package | Version | License | Copyright / authors | Project |",
    "| :-- | :-- | :-- | :-- | :-- |",
  );

  for (const pkg of packages) {
    lines.push(
      `| ${cell(pkg.id)} | ${cell(pkg.version)} | ${cell(pkg.licenseLabel)} | ${cell(pkg.copyright)} | ${cell(pkg.metadata?.projectUrl ?? "")} |`,
    );
  }

  if (urlReferences.size) {
    lines.push("", "## License references", "");
    for (const [url, reference] of [...urlReferences.entries()].sort((a, b) => compare(a[0], b[0]))) {
      lines.push(`- ${url}`);
      lines.push(`  - Packages: ${[...reference.packages].sort(compare).join(", ")}`);
      if (reference.note) lines.push(`  - ${reference.note}`);
    }
  }

  lines.push("", "## License texts", "");
  for (const section of [...sections.values()].sort((a, b) => compare(a.title, b.title))) {
    lines.push(`### ${section.title}`, "");
    lines.push(`Packages: ${[...section.packages].sort(compare).join(", ")}`, "");
    lines.push("```text", section.text.trimEnd(), "```", "");
  }

  return `${lines.join("\n").trimEnd()}\n`;
}

function buildJsonDocument() {
  const licenseText = normalizeText(fs.readFileSync(path.join(repoRoot, "LICENSE"), "utf8"));
  const licenseSections = [...sections.values()].sort((a, b) => compare(a.title, b.title));
  const titleCounts = new Map();
  for (const section of licenseSections) {
    titleCounts.set(section.title, (titleCounts.get(section.title) ?? 0) + 1);
  }

  const uniqueSections = licenseSections.map((section) => {
    let title = section.title;
    if (titleCounts.get(section.title) > 1) {
      const firstPackage = [...section.packages].sort(compare)[0];
      const extra = section.packages.size > 1 ? ` +${section.packages.size - 1}` : "";
      title = `${title} — ${firstPackage}${extra}`;
    }

    return { title, text: section.text };
  });

  return `${JSON.stringify(
    {
      packages: packages.map((pkg) => ({
        id: pkg.id,
        version: pkg.version,
        license: pkg.licenseLabel,
        copyright: pkg.copyright,
        project: pkg.metadata?.projectUrl ?? "",
      })),
      sections: [
        { title: "GNU General Public License v3.0", text: licenseText },
        ...uniqueSections,
      ],
    },
    null,
    2,
  )}\n`;
}

function normalizeText(text) {
  return text.replace(/^\uFEFF/, "").replace(/\r\n?/g, "\n");
}

function hash(buffer) {
  return crypto.createHash("sha256").update(buffer).digest("hex");
}

function match(text, regex) {
  return regex.exec(text)?.[1] ?? "";
}

function decodeXml(value) {
  return value
    .replace(/&lt;/g, "<")
    .replace(/&gt;/g, ">")
    .replace(/&quot;/g, '"')
    .replace(/&apos;/g, "'")
    .replace(/&amp;/g, "&");
}

function cell(value) {
  return (value ?? "").replace(/\|/g, "\\|").replace(/\r?\n/g, " ");
}

function compare(a, b) {
  return a.localeCompare(b, "en", { sensitivity: "base" });
}

function fail(message) {
  console.error(`error: ${message}`);
  process.exit(1);
}
