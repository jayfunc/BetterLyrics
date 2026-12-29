## Contributing / 贡献

### Code / 代码

We welcome code contributions through GitHub Pull Requests:

1. Fork the repository and create a branch from `dev`.
2. Make your changes and keep each commit focused.
3. Open a Pull Request targeting `dev`, describing what changed and how you tested it.

欢迎通过 GitHub Pull Request 贡献代码：

1. Fork 本仓库，并基于 `dev` 分支创建自己的分支。
2. 完成修改，并尽量让每个提交聚焦于一件事。
3. 向 `dev` 分支提交 Pull Request，说明改动内容与验证方式。

[Open a Pull Request / 提交 Pull Request](https://github.com/jayfunc/BetterLyrics/pulls)

### Contributors / 贡献者名单

- Contributor and donor lists live in `Assets/Data/Contributors.csv` and `Assets/Data/Donors.csv`; the app reads them directly.
- After editing either CSV, run `node tools/contributors/generate.mjs`. It rewrites the contributor tables in both READMEs and the donor table in `docs/SPONSORS.md`; `config.json` maps badge emoji and the core maintainer role.
- 贡献者与赞助者名单以 `Assets/Data/Contributors.csv`、`Assets/Data/Donors.csv` 为唯一来源；修改任一 CSV 后运行上述脚本同步 README 与 `docs/SPONSORS.md`（徽章与核心维护者文案在 `tools/contributors/config.json`）。

### Third-party notices / 第三方许可

- `THIRD-PARTY-NOTICES.md` is generated from the NuGet graph. After changing NuGet dependencies, run `node tools/third-party-notices/generate.mjs` and commit the result. The generated `THIRD-PARTY-NOTICES.json` feeds the structured license viewer in the About screen.
- License texts live in `tools/third-party-notices/license-texts/`; packages whose NuGet metadata does not declare a license are mapped in `overrides.json`.
- Packaging regenerates the file with `--strict` and ships it inside the MSIX and next to the sideload package.
- 修改 NuGet 依赖后运行 `node tools/third-party-notices/generate.mjs` 并提交生成结果；许可证正文在 `tools/third-party-notices/license-texts/`，未声明许可的包在 `overrides.json` 中映射；打包时会以 `--strict` 重新生成，并放入 MSIX 与 sideload 包旁。

---

## 🌍 Translation / 翻译

We want **BetterLyrics** to be accessible to everyone, and we are grateful to everyone who has helped improve its translations.

我们致力于让 **BetterLyrics** 面向全球用户，感谢每一位曾为翻译改进提供帮助的朋友。

### Punctuation / 标点

Keep punctuation consistent across languages, but use each language's own marks.

- Do not end UI labels, headers, option names, placeholders, or single-sentence descriptions with a sentence mark — even when they contain commas, semicolons, dashes, placeholders, slashes, or quotation marks (e.g. `MediaFieldRuleKindTemplate.Content` = `Template: {field} placeholders`).
- End multi-sentence descriptions and messages (InfoBars, errors, notices) with the language's sentence mark: `.` in English, `。` in Chinese/Japanese, `।` in Hindi, `.` in Arabic; Thai usually omits it.
- Keep meaningful ending marks such as `?`/`？`, `!`/`！`, `:`/`：`, trailing commas, and ellipses. Do not strip dots from abbreviations or file extensions (`e.g.`, `Hrs.`, `.lrc`).
- In Chinese and Japanese, use full-width punctuation and do not mix half-width `, . ; : ? ! ( )` into CJK text. Use `……` for Chinese ellipsis and `…` for Japanese.
- Simplified Chinese uses curly double quotes `“”`; Traditional Chinese and Japanese use corner brackets `「」`. English uses straight double quotes `"..."`.
- Do not put a space after full-width punctuation. Keep a space between CJK and Latin/digits (`LX Music 服务器`), and between numbers and units (`0 毫秒`, `3 分钟`).
- French uses a non-breaking space before `:`, `;`, `?`, `!` and inside `« »`.
- When a sentence is split across multiple resource entries, apply the rule to each entry and keep commas or spaces on earlier fragments.
- Counter and unit strings follow a number: use the language's normal counter (`次`, not `次数` in Chinese), lowercase unless the language capitalizes nouns, and use the same counter across keys. Do not translate a counter as a standalone label (e.g. `Most Active` is a time-range heading, not “活跃最多”).
- Style and collection names (`LyricsSharePageStyle*`, `LyricsSharePageGroup*`) are curated design names: use the native art/design term, not a literal translation (French `Lamelles de bambou`, not `Bambou`; Arabic `ريترو`, not `رجعي`), and keep them short.
- Story fragments sit around inserted numbers: the unit must match the data (tracks, plays, days, hours). For example `StoryPageOverviewCountUnit` is tracks (`首`), not times (`次`), and a word like `一场` must not precede a count greater than one.
- The Music Memoir / StoryPage slides are an exception: they must be elegant, poetic, and rhyme within each scene, but never end with a sentence mark. Avoid flattening them into literal UI phrasing.

保持一致，但使用各语言自己的标点：

- 界面标签、标题、选项名、占位符和单句说明，句尾都不加句末标点，即使中间包含逗号、分号、破折号、占位符 `{}`、斜杠或引号（如 `MediaFieldRuleKindTemplate.Content` = `模板：{field} 占位符`）。
- 多句说明和提示消息（InfoBar、错误、通知）按语言补上句末标点：英文 `.`、中/日 `。`、印地语 `।`、阿拉伯语 `.`；泰语通常不加。
- 保留有意义的结尾符号（`?`/`？`、`!`/`！`、`:`/`：`、结尾逗号、省略号）；不要删掉缩写或扩展名里的点（`e.g.`、`Hrs.`、`.lrc`）。
- 中文和日文使用全角标点，不要把半角 `, . ; : ? ! ( )` 混进中日文。中文省略号用 `……`，日文用 `…`。
- 简体中文用弯引号 `“”`，繁体中文和日文用直角引号 `「」`，英文用直引号 `"..."`。
- 全角标点后不加空格；中英文、数字与单位之间保留空格（`LX Music 服务器`、`0 毫秒`、`3 分钟`）。
- 法文在 `:`、`;`、`?`、`!` 前和 `« »` 内使用不换行空格。
- 一句文案被拆成多条资源时，每条分别按此规则处理，中间片段保留逗号或空格。
- 计数与单位跟在数字后面：使用该语言常用的量词（中文用 `次`，不用 `次数`），除名词需大写语种外一律小写，并与其他键保持同一个量词；不要把计数翻成独立标签（如 `Most Active` 是时段标题，不要写成“活跃最多”）。
- 样式与系列名（`LyricsSharePageStyle*`、`LyricsSharePageGroup*`）是策展名，不是描述：使用该语言既有的艺术/设计术语，不要逐词直译（法语 `Lamelles de bambou`，不是 `Bambou`；阿拉伯语 `ريترو`，不是 `رجعي`），并保持简短。
- 回忆录片段夹着插入的数字，单位必须和数据一致（曲目、播放、天数、小时）。例如 `StoryPageOverviewCountUnit` 是曲目（`首`），不是次数（`次`）；`一场` 这类词不能放在可能大于 1 的计数前面。
- 音乐回忆录（StoryPage）slides 是特例：文案必须优雅、诗意，并在每个场景内押韵，但句尾不加句点，不要写成生硬的界面提示语。

---

### Resource files / 资源文件

- All UI copy lives in `src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3/Strings/<locale>/Resources.resw`. Do not hard-code user-facing text in XAML or C#.
- `en` is the source and the only locale file code contributors should edit. Add or remove the key in `en`, keep its key order; maintainers regenerate the other locales from it with the translation prompt (see below).
- XAML binds through `x:Uid`, so its resource is `<Uid>.<Property>` (e.g. `x:Uid="AboutControlCheckUpdate"` → `AboutControlCheckUpdate.Content`); the property must exist on that control. Code loads the same key with `/` instead of `.` (`GetLocalizedString("AboutControlCheckUpdate/Content")`). Use a key without a property suffix only for plain strings that `x:Uid` never applies.
- Keys are ASCII PascalCase, use one dot for the property, and start with the page, control or shared feature name. Do not create both `Foo` and `Foo.Bar`, and do not rename a key just to reword its value.
- Run `node tools/i18n/check.mjs` after changing resources, `x:Uid`s or resource lookups. It checks locale key order, placeholders, `x:Uid` resolution, unreferenced keys and property suffixes.
- Put locale-specific separators in resources instead of hard-coding them. `ListSeparator` is shared by list-style messages: `、` for Chinese/Japanese, `، ` for Arabic, `, ` for other languages.

- 所有界面文案都在 `src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3/Strings/<locale>/Resources.resw`，不要在 XAML 或 C# 里硬编码用户可见文本。
- 以 `en` 为源，也是代码贡献者唯一需要修改的语言文件；新增或删除键时只改 `en` 并保持键顺序，其他语言由维护者通过翻译提示词重新生成（见下文）。
- XAML 通过 `x:Uid` 绑定，资源键为 `<Uid>.<Property>`（如 `x:Uid="AboutControlCheckUpdate"` 对应 `AboutControlCheckUpdate.Content`），属性必须真实存在于该控件上；代码取值时把 `.` 换成 `/`（`GetLocalizedString("AboutControlCheckUpdate/Content")`）。只有从不被 `x:Uid` 使用的纯字符串才允许无后缀键。
- 键名使用 ASCII PascalCase，属性前只留一个点，并以页面、控件或共享功能名开头。不要同时创建 `Foo` 和 `Foo.Bar`，也不要只为改写文案而重命名键。
- 修改资源、`x:Uid` 或取值代码后运行 `node tools/i18n/check.mjs`，检查各语言键顺序、占位符、`x:Uid` 解析、未引用键与属性后缀。
- 语言相关的分隔符也应放进资源，不要硬编码。`ListSeparator` 用于列表类消息：中日文用 `、`，阿拉伯语用 `، `，其他语言用 `, `。

---

### Translation workflow / 翻译方式

**Please do not submit translations directly.** All locales are generated from the English source with a maintained prompt, and its rules (placeholders, punctuation, spacing, tone) live in the translation prompt below. Hand-edited or machine-translated `Resources.resw` changes are overwritten the next time the prompt runs, so pull requests that only change translation values cannot be merged. Updates are incremental: only new or changed English keys, or values that violate a documented rule, are regenerated; a full re-translation is an explicit maintainer decision.

The contributors listed below helped through our former Crowdin platform. Since Crowdin reached its free usage limit, translations are produced with AI from that prompt.

If a translation is wrong or reads awkwardly, please [open an issue](https://github.com/jayfunc/BetterLyrics/issues) with the language, the key or visible text, and a suggested wording. Accepted suggestions are folded into the English source or the prompt, then the locale is regenerated.

**请勿直接提交翻译。** 所有语言都由维护者依据英文源、通过固定提示词统一生成，占位符、标点、空格与语气规则见下文的翻译提示词。手工修改或机器翻译的 `Resources.resw` 会在下次运行提示词时被覆盖，因此仅改动译文取值的 Pull Request 无法合并。译文按增量更新：只重新生成新增/变更的英文键，或违反已记录规则的取值；整语言重翻必须由维护者明确决定。

下方列出的贡献者曾通过我们以往使用的 Crowdin 平台参与翻译。由于 Crowdin 已达到免费额度上限，今后翻译将由该提示词借助 AI 生成。

如果你发现译文有误或不够自然，请[提交 Issue](https://github.com/jayfunc/BetterLyrics/issues)，注明语言、相关键名或界面文案，并附上建议译法。被采纳的建议会合并进英文源或提示词，再重新生成对应语言。

### Translation prompt / 翻译提示词

Maintainers run this prompt verbatim. Apply it incrementally: translate only keys added or changed in `en`, insert them at the same position in every locale, keep the one-line entry style and the UTF-8 BOM/CRLF, and never rename or reorder keys. A full regeneration is an explicit decision.

维护者按以下提示词原样执行。默认增量处理：只翻译 `en` 新增或修改的键，插入到各语言对应位置，保持单行条目与 UTF-8 BOM/CRLF，不改名、不重排；整语言重翻需明确决定。

```text
You are a professional UI localizer for BetterLyrics, a Windows 10/11 music player (WinUI 3) that shows synchronized lyrics, floating desktop lyrics, album-art effects, local playlists, listening statistics and a "Music Memoir" recap.

Input: <locale name> (<locale code>) and a list of resource key → English value pairs.
Output: a JSON object { "Key": "translated value" } for exactly those keys. No prose, no markdown.

Rules:
1. Localize meaning and UI intent, not wording. Keep labels short enough for existing layouts.
2. Copy placeholders byte-for-byte: {0}, {1}, {2}, {field}, {Artist}, {Title}, {BPM}, {name}, ${name}, $1, $2, and pattern literals such as *. Never translate text inside braces.
3. Preserve every leading, trailing and internal space exactly. Some values are fragments joined with runtime values or other fragments.
4. Keep product, brand and protocol names in Latin script: BetterLyrics, Windows, Microsoft Store, LX Music, Bilibili, Spotify, YouTube Music, LibreTranslate, SMTC.
5. Escape XML when present: & → &amp;, < → &lt;, > → &gt;.
6. Punctuation:
   - No sentence mark at the end of UI labels, headers, option names, placeholders or single-sentence descriptions — even when they contain commas, semicolons, dashes, placeholders, slashes or quotes.
   - End multi-sentence descriptions and messages (InfoBars, errors, notices) with the language's mark: . for English and most European languages, 。 for Chinese/Japanese, । for Hindi, . for Arabic. Thai usually omits it.
   - Keep meaningful endings: ?/？, !/！, :/：, trailing commas, ellipses, abbreviation dots (e.g., Hrs., .lrc).
   - CJK: full-width punctuation only, no half-width , . ; : ? ! ( ). Chinese ellipsis ……, Japanese …
   - Simplified Chinese quotes “”; Traditional Chinese and Japanese 「」; English "...".
   - No space after full-width punctuation. One space between CJK and Latin/digits (LX Music 服务器) and between numbers and units (0 毫秒, 3 分钟).
   - French: U+00A0 before : ; ? ! and inside « ».
7. When a sentence is split across several keys, translate each fragment so the concatenation reads naturally. Keep commas and spaces on earlier fragments.
8. Keys ending in .Header/.Text/.Content are usually short UI labels. Keys containing Description, InfoBar, Error, Fail, Success, Hint, Help, Loading or Connecting may be full sentences.
9. StoryPage*Text* keys are one poem split into fragments. Make it elegant and poetic, rhyme within each scene, never end with a sentence mark, and keep each fragment grammatical around the runtime values inserted between fragments. Do not flatten it into literal UI phrasing.
10. Reuse terminology already present in that locale file for recurring concepts (lyrics, playlist, album, artist, settings, playback source). Read nearby entries before deciding.
11. Keep strings that are only a number, symbol, product name or file extension unchanged.
12. Counter suffixes (keys containing CountText or Unit, or a bare ...Times) follow a number: use the locale's normal counter, lowercase unless nouns are capitalized, no colon, and the same counter used elsewhere in that locale (zh-Hans 次, not 次数; zh-Hant 次; ja 回; ko 회).
13. Keys with MostActive or LeastActive describe the hour with the most or least listening. Translate the implied noun as a native heading (zh-Hans 最活跃时段 / 最不活跃时段, ja 最も多い時間帯 / 最も少ない時間帯, ko 가장 활발한 시간대 / 가장 한산한 시간대), never a word-by-word calque like 活跃最多 or 활동 최대.
14. Do not calque labels. When the source is a bare phrase such as Most Active, write what a native app would put on that card, not a literal reordering of the English words.
15. If a bare counter suffix inflects for number and no single form is correct for every count (en, es, it, pt, ru, ar), flag it instead of guessing.
16. Style and collection names (LyricsSharePageStyle*, LyricsSharePageGroup*) are curated design names, not descriptions. Use the established native design term, keep them to 1–3 words, and adapt marketing English instead of translating word by word (Ink wash → fr Lavis, de Tuschemalerei; Bamboo slips → fr Lamelles de bambou; Minimal → hi मिनिमल, not न्यूनतम).
17. Avoid words with the wrong connotation. Arabic رجعي means "reactionary"; use ريترو for Retro. Keep brand names MSN, QQ, CD, Polaroid and Cyberpunk in their usual local form.
18. Group labels are categories: use the plural when the language inflects and the group holds several styles (fr Objets réels, es Objetos físicos).
19. Story fragments sit around inserted numbers. Match the unit to the data: TotalTracksPlayed uses tracks (首/曲/곡), PlayCount uses times or plays, LongestStreakDays uses days, TotalDuration uses hours. Never use a "times" unit for a track count, and never put a word like "once" (一场) before a count that can exceed one.
```

The same applies in reverse for the style and counter rules above: a key changes only when the English source changed or its value violates a documented rule.

反向同理：只有英文源变更，或取值违反已记录规则时才改键；不要因为“可以更优雅”而重写。

---

### Past translation contributors / 往期翻译贡献者

| Language / 语言 | Code | Contributors / 贡献者 |
| --- | --- | --- |
| English | en | jayfunc |
| Italian (Italiano) | it | pascal-00 |
| Japanese (日本語) | ja | SuHeAndZl |
| Simplified Chinese (简体中文) | zh-Hans | jayfunc borcolasky |
| Traditional Chinese (繁體中文) | zh-Hant | borcolasky SuHeAndZl |

> 💡 **Note / 提示:** To keep the list concise, minor contributions (e.g., translating only a few strings) may not be explicitly listed above, but we are deeply grateful for every helper!
> 为了保持列表简洁，较小的贡献（如仅翻译了个别词条）可能不会在上方明确列出，但我们由衷感谢每一位热心帮助的朋友！
