import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const stringsDir = path.join(
  root,
  "src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3/Strings",
);
const sourceLocale = "en";
const errors = [];
const warnings = [];
const fail = (message) => errors.push(message);
const warn = (message) => warnings.push(message);

function readEntries(file) {
  const xml = fs.readFileSync(file, "utf8").replace(/<!--[\s\S]*?-->/g, "");
  return [...xml.matchAll(/<data name="([^"]+)"[^>]*>\s*<value>([\s\S]*?)<\/value>/g)].map(
    (match) => ({ key: match[1], value: match[2] }),
  );
}

function walk(dir, files = []) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (entry.name === "obj" || entry.name === "bin" || entry.name === "node_modules") continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full, files);
    else files.push(full);
  }
  return files;
}

const locales = fs
  .readdirSync(stringsDir, { withFileTypes: true })
  .filter((entry) => entry.isDirectory())
  .map((entry) => entry.name)
  .sort();

if (!locales.includes(sourceLocale)) fail(`missing source locale: ${sourceLocale}`);

const source = readEntries(path.join(stringsDir, sourceLocale, "Resources.resw"));
const sourceKeys = source.map((entry) => entry.key);
const sourceByKey = new Map(source.map((entry) => [entry.key, entry.value]));

const keyPattern = /^[A-Z][A-Za-z0-9]*(?:\.[A-Z][A-Za-z0-9]*)*$/;
const placeholderPattern = /\$\{[^}]+\}|\$\d+|\{[^}]+\}/g;

function placeholders(value) {
  return (value.match(placeholderPattern) ?? []).sort();
}

const lowercaseKeys = new Map();
for (const key of sourceKeys) {
  if (!keyPattern.test(key)) fail(`invalid key name: ${key}`);
  const lower = key.toLowerCase();
  if (lowercaseKeys.has(lower)) fail(`duplicate key ignoring case: ${key} and ${lowercaseKeys.get(lower)}`);
  lowercaseKeys.set(lower, key);
}
for (const key of sourceKeys) {
  if (key.includes(".") && sourceKeys.includes(key.slice(0, key.indexOf(".")))) {
    fail(`a plain key and property keys cannot share a name: ${key}`);
  }
}

for (const locale of locales) {
  if (locale === sourceLocale) continue;
  const entries = readEntries(path.join(stringsDir, locale, "Resources.resw"));
  const keys = entries.map((entry) => entry.key);

  if (keys.length !== sourceKeys.length) {
    fail(`${locale}: has ${keys.length} keys, expected ${sourceKeys.length}`);
  }
  for (let index = 0; index < Math.max(keys.length, sourceKeys.length); index++) {
    if (keys[index] !== sourceKeys[index]) {
      fail(`${locale}: key #${index + 1} is "${keys[index] ?? "<missing>"}", expected "${sourceKeys[index] ?? "<missing>"}"`);
      break;
    }
  }

  const byKey = new Map(entries.map((entry) => [entry.key, entry.value]));
  for (const key of sourceKeys) {
    const value = byKey.get(key);
    if (value === undefined) continue;
    const expected = placeholders(sourceByKey.get(key));
    const actual = placeholders(value);
    if (expected.join("|") !== actual.join("|")) {
      fail(`${locale}: placeholders differ for ${key}: expected [${expected.join(", ")}], got [${actual.join(", ")}]`);
    }
  }
}

const sourceFiles = walk(path.join(root, "src"));
const xamlFiles = sourceFiles.filter((file) => file.endsWith(".xaml"));
const codeFiles = sourceFiles.filter((file) => file.endsWith(".cs") || file.endsWith(".xaml"));
const haystack = codeFiles.map((file) => fs.readFileSync(file, "utf8")).join("\n");
const xUids = new Set();
for (const file of xamlFiles) {
  for (const match of fs.readFileSync(file, "utf8").matchAll(/x:Uid="([^"]+)"/g)) {
    xUids.add(match[1]);
  }
}

for (const uid of xUids) {
  if (!sourceKeys.some((key) => key.startsWith(`${uid}.`))) {
    fail(`x:Uid "${uid}" has no matching resource key`);
  }
}

const dynamicKeyPatterns = [
  /^LayoutEditorControlComponent/,
  /Layout$/,
  /^LyricsSharePage(?:Group|Style)/,
  /^LyricsTrackType/,
  /^MediaFieldSnippet/,
  /^Persona/,
];
for (const key of sourceKeys) {
  if (dynamicKeyPatterns.some((pattern) => pattern.test(key))) continue;
  const isDotted = key.includes(".");
  const prefix = isDotted ? key.slice(0, key.lastIndexOf(".")) : null;
  const referenced = isDotted
    ? xUids.has(prefix) || haystack.includes(prefix) || haystack.includes(key)
    : haystack.includes(key);
  if (!referenced) warn(`unreferenced resource key: ${key}`);
}

const expectedSuffixes = {
  TextBlock: ["Text"],
  Button: ["Content"],
  ToggleButton: ["Content"],
  RadioButton: ["Content"],
  CheckBox: ["Content"],
  MenuFlyoutItem: ["Text"],
  TextBox: ["Header", "PlaceholderText"],
  ComboBox: ["Header", "PlaceholderText"],
  ComboBoxItem: ["Content"],
  SettingsCard: ["Header", "Description", "Content"],
  SettingsExpander: ["Header", "Description"],
  InfoBar: ["Title", "Message"],
  HyperlinkButton: ["Content"],
  AppBarButton: ["Label"],
  NavigationViewItem: ["Content"],
  ToggleSwitch: ["Header", "OnContent", "OffContent"],
};
for (const file of xamlFiles) {
  const text = fs.readFileSync(file, "utf8");
  for (const match of text.matchAll(/<([A-Za-z:]+)\b[^>]*?x:Uid="([^"]+)"[\s\S]*?>/g)) {
    const tag = match[1].split(":").pop();
    const uid = match[2];
    const allowed = expectedSuffixes[tag];
    if (!allowed) continue;
    const suffixes = sourceKeys
      .filter((key) => key.startsWith(`${uid}.`))
      .map((key) => key.slice(uid.length + 1));
    if (suffixes.length && !suffixes.some((suffix) => allowed.includes(suffix))) {
      warn(`${path.relative(root, file)}: x:Uid "${uid}" sets ${suffixes.join(", ")} on ${tag}`);
    }
  }
}

const verbose = process.argv.includes("--verbose");
for (const message of (verbose ? warnings : warnings.slice(0, 10))) {
  console.warn(`warning: ${message}`);
}
if (!verbose && warnings.length > 10) {
  console.warn(`warning: ... and ${warnings.length - 10} more (run with --verbose)`);
}
for (const message of errors) console.error(`error: ${message}`);
console.log(
  `${locales.length} locales, ${sourceKeys.length} keys: ${errors.length} errors, ${warnings.length} warnings`,
);
process.exitCode = errors.length > 0 ? 1 : 0;