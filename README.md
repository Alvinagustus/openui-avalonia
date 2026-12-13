# OpenUI.Avalonia

**Native C# / .NET 7 OpenUI Lang 1.1 runtime and Skia GPU-accelerated streaming renderer for Avalonia UI.**

Render streaming AI-generated interfaces natively on **Windows, macOS, and Linux** desktop — **zero browser, zero WebView, zero Node.js/JS runtime**.

Built for **Burn The Chat — Track 01: Firestarter (`Renderer`)**.

---

## Highlights

- **59 / 59 Official OpenUI 1.0 Conformance Fixtures Passing** — Zero-dependency pure C# lexer, implicit-closer, streaming parser, statement merger, expression evaluator, and reactive runtime (`OpenUI.Lang`).
- **True Token-by-Token Streaming** — Unclosed strings, arrays, objects, and incomplete statements render incrementally as chunks arrive via `PushChunk(chunk)` / `EndStream()`.
- **Retained Skia Visual Reconciler (`OpenUI.Avalonia`)** — Statement-keyed in-place reconciliation (`statementId + treePath`) preserves `TextBox` instances, keyboard focus, caret position, and user-typed text across both streaming updates and edit-mode patches (`alert = null`).
- **34 Native Controls + 4 Custom Skia Charts** — Includes async `Image(src, alt?, height?)` plus vector `SkiaBarChart`, `SkiaLineChart`, `SkiaAreaChart`, and `SkiaPieChart` drawn directly via Avalonia's Skia `DrawingContext` with zero external charting dependencies.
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
│ • 34 Native Component Adapters            │
│ • SkiaBarChart / Line / Area / Pie        │
│ • OpenUIRenderer (drop-in UserControl)    │
└───────────────────────────────────────────┘
```

### Repository Structure

- `src/OpenUI.Lang/` — Pure C# zero-dependency OpenUI Lang 1.1 parser, evaluator, schema builder, and reactive runtime.
- `src/OpenUI.Avalonia/` — Avalonia `11.2.8` retained streaming renderer, theme tokens (`Dark` / `Light`), Skia charts, and `OpenUIRenderer` control.
- `samples/OpenUI.Avalonia.Demo/` — Interactive desktop showcase with 4 offline streaming/patching/recovery scenarios + optional live SSE LLM streaming, preset prompt chips, `search_images` Photo Gallery, and one-click **Fix Errors**.
- `tests/OpenUI.Lang.Tests/` — **59/59** official OpenUI 1.0 conformance fixture tests (bundled in `tests/OpenUI.Lang.Tests/fixtures/1.0`).
- `tests/OpenUI.Avalonia.Tests/` — **10/10** headless Avalonia UI reconciler, binding, action, `Image`, and Skia chart tests.

---

## Quick Start

### Prerequisites

- [.NET 7 SDK](https://dotnet.microsoft.com/download/dotnet/7.0) (verified on `7.0.306`)

### 1. Run All Tests (69 / 69)

```bash
git clone https://github.com/<your-handle>/openui-avalonia.git
cd openui-avalonia
dotnet test OpenUI.Avalonia.sln
```

Expected result:
- `OpenUI.Lang.Tests`: **59 passed**
- `OpenUI.Avalonia.Tests`: **10 passed**

### 2. Launch the Native Desktop Demo

```bash
dotnet run --project samples/OpenUI.Avalonia.Demo
```

Inside the demo app:
1. **1. Streaming Dashboard** — Watch KPIs, Skia `BarChart`, `LineChart`, `PieChart`, and `Table` render live chunk-by-chunk.
2. **2. Interactive Triage** — Test two-way `$state` bindings, validation rules, and `Action([@Set(...), @ToAssistant(...)])` host events.
3. **3. Edit-Mode Patch** — Type into the `Input` field, then click **Apply Edit Patch** (`alert = null`) and verify your `TextBox` text and focus remain intact while the alert banner disappears and the `AreaChart` updates.
4. **4. Error Recovery** — Inspect spec-compliant drop-and-render recovery (`UnknownWidget` and invalid `Metric` dropped gracefully while `Tabs`, `ProgressBar`, and `CodeBlock` render cleanly).
5. **5. Live LLM (Optional)** — Copy `.env.example` to `.env.local` (gitignored) and set `THESYS_API_KEY` to stream OpenUI Lang directly from **OpenUI Gateway** (`https://api.thesys.dev/v1/chat/completions`, defaulting to the free `google/gemini-4-neon-free` model). Includes 5 one-click preset prompt chips (including **Photo Gallery**, which calls OpenUI Gateway's `search_images` endpoint and renders real photos into native `Image` controls) plus a one-click **Fix Errors** repair button:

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
renderer.PushChunk("kpi = Metric(\"Tests\", \"69/69\", \"+100%\", \"up\")\n");
renderer.EndStream();
```

---

## Supported Components (34 Built-in)

| Category | Components |
| --- | --- |
| **Layout & Navigation** | `Stack`, `Card`, `CardHeader`, `Header`, `Divider`, `Tabs`, `TabItem`, `List` |
| **Typography & Data** | `Text`, `Metric`, `Stat`, `Tag`, `Badge`, `Callout`, `ProgressBar`, `Progress`, `CodeBlock`, `Image`, `Table`, `Col` |
| **Forms & Actions** | `Button`, `Form`, `FormControl`, `Input`, `TextArea`, `Select`, `SelectItem`, `Checkbox`, `Toggle` |
| **Skia GPU Charts** | `Series`, `BarChart`, `LineChart`, `AreaChart`, `PieChart` |

---

## License

MIT — see [LICENSE](LICENSE).
