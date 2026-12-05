# Tasks

## 1. Parser in Shared

- [x] 1.1 Add `ImportFileParser` to `Shared/` that inspects the top-level JSON value and returns tracked items (nulls removed), an optional identity and an error message; verify `dotnet build` succeeds
- [x] 1.2 Add `Shared.Tests/ImportFileParserTests.cs` covering: export format with identity, plain array (null identity), null entries skipped, top-level string rejected, malformed JSON rejected; verify `dotnet test` passes

## 2. Import page

- [x] 2.1 Replace the deserialisation in `Client/Pages/Import.razor` (`AnalyzeImportFileAsync`) with `ImportFileParser`, keeping existing messages for no file and malformed JSON; verify `dotnet build` succeeds
- [x] 2.2 Run the client and import a plain-array file and an exported file; verify both import, the array import shows no identity confirmation and leaves the identity shown in Settings unchanged

## Workflow follow-up

- Archive the change after review so `data-export-import` gains the new requirements.
