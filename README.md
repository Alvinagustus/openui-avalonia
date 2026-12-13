# OpenUI.Avalonia

**Native C# / .NET 7 OpenUI Lang 1.1 runtime and Skia GPU-accelerated streaming renderer for Avalonia UI.**

[![OpenUI Lang 1.1](https://img.shields.io/badge/OpenUI%20Lang-1.1-f97316?style=flat-square)](https://github.com/thesysdev/openui)
[![Official Conformance](https://img.shields.io/badge/Conformance-71%2F71%20PASS-34d399?style=flat-square)](#conformance--verification)
[![Native Controls](https://img.shields.io/badge/Avalonia%20Controls-68%20Native-38bdf8?style=flat-square)](#supported-components-68-built-in)
[![Skia Charts](https://img.shields.io/badge/Skia%20GPU%20Charts-8%20Vector-a78bfa?style=flat-square)](#supported-components-68-built-in)
[![Tests](https://img.shields.io/badge/dotnet%20test-85%2F85%20passing-34d399?style=flat-square)](#1-run-all-tests-85--85)
[![License: MIT](https://img.shields.io/badge/License-MIT-fbbf24?style=flat-square)](LICENSE)

Render streaming AI-generated interfaces natively on **Windows, macOS, and Linux** desktop — **zero browser, zero WebView, zero Node.js/JS runtime**.

Built for **Burn The Chat — Track 01: Firestarter (`Renderer`)**.

---

## Screenshots

| Streaming Skia GPU Dashboard | Interactive Triage (`$state` & Validation) |
| :---: | :---: |
| ![Streaming Dashboard](docs/screenshots/01_streaming_dashboard.png) | ![Interactive Triage](docs/screenshots/02_interactive_triage.png) |

| Edit-Mode Live Patching (`TextBox` Focus Preserved) | Live LLM + `search_images` Photo Gallery |
| :---: | :---: |
| ![Edit-Mode Patch](docs/screenshots/03_edit_mode_patch.png) | ![Live LLM Photo Gallery](docs/screenshots/04_live_llm_gallery.png) |

---

## Highlights

- **71 / 71 Official OpenUI 1.0 Conformance + Byte-Prefix Chaos** — Zero-dependency pure C# lexer, implicit-closer, streaming parser, statement merger, expression evaluator, and reactive runtime (`OpenUI.Lang`) passing **59/59 Level-1** fixtures, **12/12 Level-2 `interactions.json`** fixtures, and an **Every-Prefix Byte Chaos Test** streaming every single character prefix without crashing.
- **True Token-by-Token Streaming** — Unclosed strings, arrays, objects, and incomplete statements render incrementally as chunks arrive via `PushChunk(chunk)` / `EndStream()`.
- **Retained Skia Visual Reconciler (`OpenUI.Avalonia`)** — Statement-keyed in-place reconciliation (`statementId + treePath`) preserves `TextBox` instances, keyboard focus, caret position, and user-typed text across both streaming updates and edit-mode patches (`alert = null`).
- **68 Native Controls + 8 Custom Skia Charts** — Covers `@openuidev/react-ui` display, layout, form, and media primitives (`Accordion`, `Steps`, `MarkDownRenderer`, `ImageGallery`, `Slider`, `RadioGroup`, `DatePicker`, async `Image`, `FollowUpBlock`, `Carousel`) plus 8 vector charts (`BarChart`, `LineChart`, `AreaChart`, `PieChart`, `DonutChart`, `HorizontalBarChart`, `StackedBarChart`, `Sparkline`) drawn directly via Avalonia's Skia `DrawingContext`.
- **Reactive `$state`, Form Validation & Host Actions** — Two-way `$state` bindings, `@Set` / `@Reset` / `@Run` / `@ToAssistant` / `@OpenUrl`, and `required` / `minLength` / `maxLength` / `email` / `pattern` field validation.
- **Fluent C# `LibraryBuilder`** — Define custom component schemas idiomatic to .NET without hand-writing JSON.

---

## Architecture

```
OpenUI Lang Stream (chunks / patches)
        │
        ▼
┌───────────────────────────────────────────┐
│ OpenUI.Lang (Pure C# / .NET 7, zero deps) │
│ • SourcePreprocessor & Lexer              │
│ • ImplicitCloser & StreamingParser        │
│ • StatementMerger (edit-mode patching)    │
│ • Evaluator ($state, @builtins, queries)  │
│ • OpenUIRuntime (actions, forms, events)  │
└───────────────────┬───────────────────────┘
                    │ EvaluationResult
                    ▼
┌───────────────────────────────────────────┐
│ OpenUI.Avalonia (Avalonia 11.2.8 + Skia)  │
│ • VisualReconciler (in-place keyed diff)  │
│ • 68 Native Component Adapters            │
│ • 8 Custom Skia DrawingContext Charts     │
│ • OpenUIRenderer (drop-in UserControl)    │
└───────────────────────────────────────────┘
```

### Repository Structure

- `src/OpenUI.Lang/` — Pure C# zero-dependency OpenUI Lang 1.1 parser, evaluator, schema builder, and reactive runtime.
- `src/OpenUI.Avalonia/` — Avalonia `11.2.8` retained streaming renderer, theme tokens (`Dark` / `Light`), 8 Skia charts, and `OpenUIRenderer` control.
- `samples/OpenUI.Avalonia.Minimal/` — Minimal ~30-line embedded `OpenUIRenderer` desktop app.
- `samples/OpenUI.Avalonia.Demo/` — Interactive split-screen desktop showcase with 4 offline streaming/patching/recovery scenarios + optional live SSE LLM streaming, preset prompt chips, `search_images` Photo Gallery, and one-click **Fix Errors**.
- `tests/OpenUI.Lang.Tests/` — **72 tests**: **59/59** Level-1 + **12/12** Level-2 `interactions.json` official OpenUI 1.0 conformance fixtures (bundled in `tests/OpenUI.Lang.Tests/fixtures/1.0`) + **1** Every-Prefix Byte Chaos test.
- `tests/OpenUI.Avalonia.Tests/` — **13/13** headless Avalonia UI reconciler, binding, action, `Image`, extended controls, and Skia chart tests.

---

## Quick Start

### Prerequisites

- [.NET 7 SDK](https://dotnet.microsoft.com/download/dotnet/7.0) (verified on `7.0.306`)

### 1. Run All Tests (85 / 85)

```bash
git clone https://github.com/Alvinagustus/openui-avalonia.git
cd openui-avalonia
dotnet test OpenUI.Avalonia.sln
```

Expected result:
- `OpenUI.Lang.Tests`: **72 passed** (59 Level-1 + 12 Level-2 interactions + Every-Prefix Byte Chaos)
- `OpenUI.Avalonia.Tests`: **13 passed**

### 2. Run the Minimal 30-Line Example or Full Desktop Demo

```bash
# Minimal 30-line embedded example
dotnet run --project samples/OpenUI.Avalonia.Minimal

# Full split-screen Studio Demo
dotnet run --project samples/OpenUI.Avalonia.Demo
```

Inside the Studio Demo:
1. **1. Streaming Dashboard** — Watch KPIs, Skia `BarChart`, `LineChart`, `PieChart`, and `Table` render live chunk-by-chunk.
2. **2. Interactive Triage** — Test two-way `$state` bindings, validation rules, and `Action([@Set(...), @ToAssistant(...)])` host events.
3. **3. Edit-Mode Patch** — Type into the `Input` field, then click **Apply Edit Patch** (`alert = null`) and verify your `TextBox` text and focus remain intact while the alert banner disappears and the `AreaChart` updates.
4. **4. Error Recovery** — Inspect spec-compliant drop-and-render recovery (`UnknownWidget` and invalid `Metric` dropped gracefully while `Tabs`, `ProgressBar`, and `CodeBlock` render cleanly).
5. **5. Live LLM (Optional)** — Copy `.env.example` to `.env.local` (gitignored) and set `THESYS_API_KEY` to stream OpenUI Lang directly from **OpenUI Gateway** (`https://api.thesys.dev/v1/chat/completions`, defaulting to `google/gemini-4-neon-free`). Includes 5 one-click preset prompt chips (including **Photo Gallery**, which calls OpenUI Gateway's `search_images` endpoint and renders real photos into native `Image` controls) plus a one-click **Fix Errors** repair button:

```bash
cp .env.example .env.local
# Edit .env.local and add your THESYS_API_KEY (npx @openuidev/cli@latest generate-api-key)
dotnet run --project samples/OpenUI.Avalonia.Demo
```

Or pass `THESYS_API_KEY` / `OPENAI_API_KEY` via your shell environment:

```powershell
# PowerShell
$env:THESYS_API_KEY = "your-api-key"
dotnet run --project samples/OpenUI.Avalonia.Demo
```

```bash
# macOS / Linux
export THESYS_API_KEY="your-api-key"
dotnet run --project samples/OpenUI.Avalonia.Demo
```

---

## Embedding `OpenUIRenderer` in Your Avalonia App

```csharp
using OpenUI.Avalonia.Controls;
using OpenUI.Avalonia.Styling;

var renderer = new OpenUIRenderer
{
    ThemeMode = OpenUIThemeMode.Dark
};

renderer.ActionTriggered += ev =>
{
    Console.WriteLine($"Action: {ev.Type} | {ev.HumanFriendlyMessage}");
};

// Stream chunks as they arrive from an LLM
renderer.PushChunk("root = Stack([hdr, kpi])\n");
renderer.PushChunk("hdr = Header(\"All Green\", \"Native Skia UI\")\n");
renderer.PushChunk("kpi = Metric(\"Tests\", \"85/85\", \"+100%\", \"up\")\n");
renderer.EndStream();
```

---

## Supported Components (68 Built-in Definitions)

Includes primary native controls, Skia charts, sub-items (`Col`, `Series`, `SelectItem`, `RadioItem`, `TabItem`), and standard OpenUI compatibility aliases (`Separator`, `Stat`, `Badge`, `Alert`, `Progress`, `ImageBlock`, `Markdown`, `SectionBlock`, `SectionItem`).

| Category | Components |
| --- | --- |
| **Layout & Navigation** | `Stack`, `Card`, `CardHeader`, `Header`, `Divider`, `Separator`, `Tabs`, `TabItem`, `Accordion`, `AccordionItem`, `SectionBlock`, `SectionItem`, `Steps`, `StepsItem`, `Carousel`, `List`, `ListBlock`, `ListItem` |
| **Typography, Media & Data** | `Text`, `TextContent`, `MarkDownRenderer`, `Markdown`, `Metric`, `Stat`, `Tag`, `Badge`, `TagBlock`, `Callout`, `Alert`, `Avatar`, `Link`, `ProgressBar`, `Progress`, `CodeBlock`, `Image`, `ImageBlock`, `ImageGallery`, `Table`, `Col` |
| **Forms, Inputs & Actions** | `Button`, `Buttons`, `FollowUpBlock`, `FollowUpItem`, `Form`, `FormControl`, `Input`, `TextArea`, `Select`, `SelectItem`, `Checkbox`, `Toggle`, `Slider`, `RadioGroup`, `RadioItem`, `CheckBoxGroup`, `CheckBoxItem`, `SwitchGroup`, `SwitchItem`, `DatePicker` |
| **Skia GPU Charts** | `Series`, `BarChart`, `LineChart`, `AreaChart`, `PieChart`, `DonutChart`, `HorizontalBarChart`, `StackedBarChart`, `Sparkline` |

---

## Conformance & Verification

- **59 / 59** official OpenUI 1.0 Level-1 fixtures (`actions`, `editing`, `entry`, `errors`, `evaluation`, `grammar`, `roundtrip`, `state`, `streaming`, `validation`)
- **12 / 12** official OpenUI 1.0 Level-2 `interactions.json` stateful action/form fixtures
- **Every-Prefix Byte Chaos Test**: streams every `1..N` character prefix across all conformance fixtures with 0 crashes
- **13 / 13** headless Avalonia UI tests verifying retained `TextBox` focus/caret, `$state` bindings, `Image`, extended controls, and Skia charts

---

## License

MIT — see [LICENSE](LICENSE).
