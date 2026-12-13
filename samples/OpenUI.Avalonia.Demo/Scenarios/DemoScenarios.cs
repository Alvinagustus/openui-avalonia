namespace OpenUI.Avalonia.Demo.Scenarios;

public sealed record DemoScenario(
    string Id,
    string Title,
    string Description,
    string Source,
    string? PatchSource = null);

public static class DemoScenarios
{
    public static IReadOnlyList<DemoScenario> All { get; } = new[]
    {
        new DemoScenario(
            Id: "dashboard",
            Title: "1. Streaming Dashboard",
            Description: "Live token-by-token Skia GPU charts (Bar, Line, Pie), KPI metrics, and service health table.",
            Source: """
                root = Stack([hdr, kpis, bar_card, mid_row, tbl_card], "column", "m")
                hdr = Header("OpenUI.Avalonia — Live Telemetry", "Native Skia GPU-accelerated streaming dashboard (zero browser)", 1)

                kpis = Stack([m1, m2, m3, m4], "row", "m")
                m1 = Card([Metric("Active Users", "48,920", "+14.2%", "up")])
                m2 = Card([Metric("P95 Latency", "38 ms", "-9.5%", "down")])
                m3 = Card([Metric("Error Rate", "0.04%", "-0.02%", "down")])
                m4 = Card([Metric("Throughput", "12.4k/s", "+22.1%", "up")])

                bar_card = Card([BarChart(["US-East", "EU-West", "AP-South", "US-West"], [s_api, s_edge], "Regional Throughput (req/s)")])
                s_api = Series("API Gateway", [4200, 3850, 2900, 3400])
                s_edge = Series("Edge Cache", [6100, 5400, 4100, 4950])

                mid_row = Stack([line_card, pie_card], "row", "m")
                line_card = Card([LineChart(["10:00", "10:05", "10:10", "10:15", "10:20", "10:25"], [s_lat], "P95 Latency Trend (ms)")])
                s_lat = Series("P95 ms", [48, 45, 42, 44, 39, 38])
                pie_card = Card([PieChart(["Web", "Desktop", "Mobile", "CLI"], [44, 28, 19, 9], "Client Traffic Mix")])

                tbl_card = Card([CardHeader("Cluster Health", "Real-time node status"), tbl])
                tbl = Table([Col("Service"), Col("Region"), Col("Latency"), Col("Status")], [
                  ["auth-core", "us-east-1", "11 ms", "healthy"],
                  ["billing-api", "eu-west-1", "24 ms", "healthy"],
                  ["inference-gw", "ap-south-1", "38 ms", "degraded"],
                  ["stream-router", "us-west-2", "15 ms", "healthy"]
                ])
                """),

        new DemoScenario(
            Id: "triage",
            Title: "2. Interactive Triage",
            Description: "Reactive $state bindings, form validation rules, and Action([@Set(...), @ToAssistant(...)]) events.",
            Source: """
                $notes = ""
                $severity = "p2"
                $escalate = false
                $updates = 0

                root = Stack([hdr, form_card, state_card], "column", "m")
                hdr = Header("Incident Triage", "Two-way $state binding, validation & host action dispatch", 2)

                form_card = Card([frm])
                frm = Form("incident_form", [fc_notes, fc_sev, chk_ack, tog_esc], btn_row)
                fc_notes = FormControl("Operator Notes", [inp_notes], "Required, minimum 4 characters")
                inp_notes = Input("notes", "Describe root cause...", "text", {required: true, minLength: 4}, $notes)
                fc_sev = FormControl("Severity", [sel_sev])
                sel_sev = Select("severity", [SelectItem("p1", "P1 — Critical"), SelectItem("p2", "P2 — High"), SelectItem("p3", "P3 — Normal")], "Select severity", null, $severity)
                chk_ack = Checkbox("ack", "Acknowledge 15-minute SLA", false)
                tog_esc = Toggle("escalate", "Escalate to On-Call", $escalate)

                btn_row = Stack([submit_btn, reset_btn], "row", "s")
                submit_btn = Button("Submit Triage", Action([@Set($updates, $updates + 1), @ToAssistant("Incident triage submitted")]), "primary")
                reset_btn = Button("Reset State", Action([@Reset($notes, $updates)]), "outline")

                state_card = Card([
                  CardHeader("Live Reactive Mirror", "Updates immediately on every keystroke or button click"),
                  Text("Notes: " + $notes),
                  Text("Severity: " + $severity + " | Escalate: " + $escalate),
                  Text("Submissions: " + $updates, "body", "semibold", "info")
                ], "sunk")
                """),

        new DemoScenario(
            Id: "patch",
            Title: "3. Edit-Mode Patch",
            Description: "Type in the note input, then click 'Apply Edit Patch' — banner deletes while your TextBox focus & text survive.",
            Source: """
                root = Stack([hdr, alert, note_card, chart_card], "column", "m")
                hdr = Header("Edit-Mode Live Patching", "Statement-keyed reconciliation preserves TextBox instance & caret", 2)
                alert = Callout("warning", "Temporary Incident Banner", "Type a note below, then click 'Apply Edit Patch' — this banner will be deleted by `alert = null` without losing your input.")

                note_card = Card([CardHeader("Operator Note (Preserved Across Patch)"), note_input])
                note_input = Input("operator_note", "Type something here before applying patch...")

                chart_card = Card([AreaChart(["10:00", "10:05", "10:10", "10:15", "10:20"], [s_traffic], "Live Traffic (req/s)")])
                s_traffic = Series("Requests/s", [420, 510, 680, 590, 640])
                """,
            PatchSource: """
                root = Stack([hdr, status_tag, note_card, chart_card], "column", "m")
                alert = null
                status_tag = Tag("Patch Applied — Alert Removed & Chart Updated", "success")
                chart_card = Card([AreaChart(["10:00", "10:05", "10:10", "10:15", "10:20", "10:25"], [s_traffic], "Live Traffic (req/s) — Patched")])
                s_traffic = Series("Requests/s", [420, 510, 680, 590, 640, 810])
                """),

        new DemoScenario(
            Id: "recovery",
            Title: "4. Error Recovery",
            Description: "Spec-compliant drop-and-render: invalid components are logged in Errors without crashing valid UI.",
            Source: """
                root = Stack([hdr, tabs, bad_comp, bad_metric], "column", "m")
                hdr = Header("Spec Recovery & Controls", "Unknown or invalid nodes drop cleanly while valid siblings render", 2)

                tabs = Tabs([tab_prog, tab_code])
                tab_prog = TabItem("progress", "Rollout", [
                  Callout("info", "Graceful Drop-and-Render", "This program intentionally includes `UnknownWidget` and a `Metric` missing its required `value` prop. Check the Errors inspector below."),
                  ProgressBar(78, 100, "Canary Rollout (78%)")
                ])
                tab_code = TabItem("code", "OpenUI Snippet", [
                  CodeBlock("root = Stack([h, m])\nh = Header(\"Hello Skia\")\nm = Metric(\"FPS\", \"60\", \"+0%\", \"up\")", "openui")
                ])

                bad_comp = UnknownWidget("ignored")
                bad_metric = Metric("Missing Value")
                """)
    };
}
