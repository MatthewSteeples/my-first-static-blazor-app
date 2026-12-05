# Design

## Context

`Import.razor` deserialises the whole file with `SerializationContext.Default.ExportData`. A top-level array throws `JsonException`, which surfaces as "Failed to parse file". The parsing lives in the page, so it has no tests. The JSON uses source-generated serialisation, and `TrackedItem[]` is already registered in `SerializationContext`.

## Goals / Non-Goals

**Goals:**
- Detect the file format from the top-level JSON value and parse both formats.
- Make the parsing testable in `Shared.Tests`.

**Non-Goals:**
- Changing the export format or adding a version field.
- Changing how items are merged or how identity confirmation works for the export format.

## Decisions

- **Add a static parser in `Shared`** (for example `ImportFileParser.Parse(string json)`) that returns the tracked items, an optional identity and an error message. `Import.razor` calls it instead of deserialising itself. *Alternative:* keep the logic in the page. Rejected because the client project has no test project.
- **Detect the format with `JsonDocument`**: read `RootElement.ValueKind`. For `Array`, deserialise as `TrackedItem[]`; for `Object`, as `ExportData`; for anything else, return the "not a tracker export" error. *Alternative:* try `ExportData` and fall back to `TrackedItem[]` on exception. Rejected because it hides the real parse error for malformed export files.
- **Plain arrays return a null identity**, which the page already treats as "no identity to import". No other page logic changes.

## Risks / Trade-offs

- [The file is parsed twice, once into `JsonDocument` and once into the typed model] → Export files are small (kilobytes), so the cost is negligible.
- [Trimming could remove `TrackedItem[]` metadata in Release builds] → It is already registered in `SerializationContext`; the tests run against Release in the Cloudflare build.
