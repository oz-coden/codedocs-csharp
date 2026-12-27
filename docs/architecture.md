# Architecture

CodeDocs.CSharp records compiler facts for one build configuration. Inspect the analysis state before publishing a snapshot. A partial compilation can omit declarations.

## Build and test

Use the .NET 10 SDK from the repository root. The [quick start](../README.md) uses a separate sample project. These commands build the tool and run its regression suite.

```sh
dotnet build CodeDocs.CSharp.sln -c Release
dotnet run --project tests/CodeDocs.Tests -c Release --no-build
```

The full suite starts an MSBuild host. If local interprocess communication is unavailable, append `-- --unit-only` to the second command. This skips the MSBuild integration tests. CI runs the full suite on Windows and Linux.

## Reproduce the public reference

The [published site](https://github.oz-coden.com/codedocs-csharp/) uses the [reference configuration](reference/codedocs.json). After the build above, run the CLI from the directory containing that configuration. This uses the local build even if a different global tool is installed.

```sh
cd docs/reference
dotnet run --project ../../src/CodeDocs.Cli -c Release --no-build -- build
cd ../..
```

Open `artifacts/self-public/html/index.html`. The sibling `markdown/` and `json/` directories are for local use. Edit the [overview](reference/overview.md) or the project and namespace notes in `docs/reference/`, then regenerate. The output directory is replaced on every successful build.

## Dependency boundaries

- **CodeDocs.Model**: Roslyn-independent semantic documents, references, stable identifiers, source declarations, diagnostics, and build options.
- **CodeDocs.Analysis**: registers MSBuild before loading its assemblies, opens projects/solutions through MSBuildWorkspace, builds compilations, and extracts source-assembly symbols. ProjectReference projects loaded into the workspace are included.
- **CodeDocs.Rendering**: consumes only CodeDocs.Model and the .NET base libraries. `HtmlRenderer`, `MarkdownRenderer`, and `JsonRenderer` can each render the same IR directly, without querying Roslyn. `SiteRenderer.RenderSnapshot` is the format-routing entry point and chooses subdirectories when multiple formats are requested.
- **CodeDocs.Cli**: validates arguments/configuration, orchestrates loading and rendering, applies incomplete-output policy, and commits output transactions.
- **CodeDocs.Tests**: executable regression suite using real Roslyn compilations and MSBuild integration fixtures.

## Reading compiler symbols

`SymbolAnalyzer` registers visible declarations across the solution before resolving references. A `SymbolReader` belongs to one compilation and owns its XML and attribute readers. Project selection never mutates another reader's context.

`CSharpDeclarations` builds linked signature tokens and formats accessors. `SymbolRelationships` takes the bound parameters, attributes, generic constraints and delegate signature already collected for each declaration. Attribute references have one collection path, even when a declaration exposes several attribute targets.

## Symbol identity and references

A symbol ID combines a project key (relative project path and workspace project name) with the XML Documentation ID. The project key distinguishes identical fully qualified names in different projects or workspace target variants. Overload parameter signatures are part of Documentation IDs. IDs are hashed with SHA-256 for deterministic filenames and explicit anchors; display names do not determine URLs.

Only symbols included in the selected documentation snapshot receive links. Display-part references preserve links inside generic and tuple signatures. Type references preserve generic arguments, array/pointer/function-pointer components, and nullable annotations. Structural relationships describe base types, interfaces, parameter/value/return types, generic constraints, and attributes. No method-body call graph is constructed.

## Renderer responsibilities

HTML owns page layout, navigation, escaping, assets, search-index serialization and HTML paths. Markdown owns headings, escaping, code fences, multi-file/single-file layout and Markdown paths. JSON owns semantic-model serialization and its options. HTML and Markdown have separate XML renderers, so format-specific markup does not require format switches in shared code.

Shared presentation code provides symbol-to-page ownership, stable type ordering, member grouping, XML section selection, plain-text summaries and safe reference resolution. Each renderer supplies its type paths to the shared symbol index. Signatures and visibility are decided during analysis, not reconstructed by presentation services. UTF-8/LF file writing is shared; destination locking, validation and replacement remain in the CLI transaction.

`inspect` uses an independent `OutlineQuery` and writes the selected declarations and XML summaries to a TextWriter. After compilation, the selector scopes visible declarations by project, namespace, type and member. Text and ID predicates operate on individual symbols before pagination. A ranked search orders all matches before paging. The JSON writer collects the selected page and reports the total match count. Inspection IDs refer to the same symbols as the full snapshot. Diagnostics use stderr. Only `build` enters the output transaction. WorkspaceLoader receives the input path, visibility and optional MSBuild configuration and target framework.

## Snapshot queries

SearchEntry projects declarations into searchable fields. SymbolKinds decodes the persisted v1 categories for queries and UI behavior. HtmlEntry adds a URL for the web index only. Presentation.Declarations supplies the stable traversal order for all three indexes. The HTML Uses pages list structural relationships, including nested types. DeclarationReferences.ForQuery combines those relationships with declaration tokens and XML references for both live inspection and offline queries. ApiSnapshot builds the reverse lookup on load.

OverloadNames compares visible call shapes within a declaring type and asks Roslyn for qualified display parts only where short names collide. IDs still come from the symbol index. A single summary extractor merges nonempty sibling XML summaries for search, coverage and member context.

ApiContract projects each declaration into named fields using qualified types and positional metadata. Attribute fields distinguish declaration, return, backing field, parameter, generic parameter, receiver and accessor targets. SnapshotDiff aligns IDs, then compares the fields in ordinal order. Display strings and sibling overloads do not participate in the comparison. Each side of a changed row carries the same field names with the old or new values. Both the public JSON loader and the private v2 HTML index use this projection.

A JSON export is the canonical input for offline queries. Searchable HTML generated without JSON also supplies a versioned Brotli-compressed lookup index by default. The browser never loads the companion file. It omits method bodies, diagnostics and raw source locations. Treat the entire directory as documentation of the selected visibility when sharing it. Set html.snapshot to false to omit the companion file.

Offline commands open a saved snapshot directly, without the configuration parser or Roslyn. The optional stdio service holds one index per process, implements the [MCP 2025-06-18 lifecycle](https://modelcontextprotocol.io/specification/2025-06-18/basic/lifecycle) and exposes search, show and uses. It accepts no paths or compilation requests from clients. Tool responses are JSON pages encoded as text. Documentation and summaries are user-authored data.

The browser modules for settings, navigation, filtering and copy actions are embedded separately and bundled into one local file at render time. The CLI and browser evaluate a [common query grammar](html-reference.md#search) in their respective runtimes. A grammar change touches [ApiQuery.cs](../src/CodeDocs.Rendering/ApiQuery.cs) and [query.js](../src/CodeDocs.Rendering/Web/query.js). Both consume [search_cases.json](../scripts/search_cases.json) in installed-tool tests.

## Information preservation

The model retains original and expanded documentation XML, ordered XML nodes and inheritdoc provenance, resolved cref references, attributes including constructor/named arguments and return targets, parameter flags, extension targets, generic constraints and attributes, accessor attributes, delegate signatures, declaration locations, declaration headers, generated-source hints, accessor information, and implicit-declaration flags. Source declaration locations on members allow clients to group a merged partial type by declaration file.

Display filtering is applied consistently to the exported snapshot and link index. It does not change the underlying compilation. Generated declarations and compiler-synthesized API members are considered alongside source-written declarations.

Attribute extraction is isolated in `AttributeReader`, including typed constants used by attribute arguments, field constants and optional defaults. The contextual `symbol` target denotes an attribute on its owning symbol; the owning IR node distinguishes type, property, event, field, parameter, accessor, generic parameter or assembly attributes. Explicit `return`, `module` and associated `field` targets are stored separately. Auto-property backing-field attributes come from associated Roslyn field symbols. Field-like event backing fields are not exposed through Roslyn's public member enumeration, so their field-target attributes are obtained from bound attribute operations, including constructor, named and typed argument values. Unbound attributes in partial compilations retain their source spelling. No backing field is promoted into a normal public member.

## Deterministic rendering

Project/type/member lists and diagnostics are sorted ordinally. No wall-clock timestamp, random ID, absolute checkout path, or temporary output path is intentionally included in generated documents. Temporary directory names are random for filesystem isolation but never enter rendered content. Output uses UTF-8 without a BOM and LF newlines.

The HTML search index has both JSON and script representations. The script representation avoids fetch restrictions under file://. Search inserts result text with textContent and links only to generated local paths. XML content is escaped; arbitrary XML tags and unsafe href schemes are not emitted as active HTML.

## Output lifecycle

1. Resolve configuration and validate input.
2. Check configured documentation paths for overlap with the output, then load and analyze the compiler snapshot.
3. Stop for Fatal, or Partial with keep-existing/fail.
4. Acquire an exclusive output lock and validate the destination.
5. Render every selected format into a sibling staging directory.
6. Validate required entrypoints, nonempty files, and generated HTML and Markdown link targets/anchors.
7. Rename an existing destination to a sibling backup.
8. Rename staging to destination; restore the backup if this fails.
9. Remove the backup after the new snapshot is committed.

A transaction can render only once and cannot commit before rendering and validation have succeeded. The output marker identifies generated directories. An existing nonempty unmanaged directory requires `--clean`. Source/repository directories and symlink paths are rejected regardless of `--clean`. Previous generated files are not copied forward, so removed symbols cannot leave stale pages. Different output formats share the same transaction.

The rename sequence is recoverable for ordinary I/O failures; it is not a filesystem transaction across crashes. If backup cleanup fails, the committed snapshot remains valid and the backup is retained.

## Extension points

Extension blocks contribute their declared members to the enclosing static class. Receiver parameters and block constraints stay separate from callable parameters. The analysis layer removes compiler grouping types and implementation methods before indexing. Classic extension methods keep their original first parameter.

The [snapshot](../schemas/api-v1.schema.json) and [query](../schemas/query-v1.schema.json) contracts are independently versioned. `JsonRenderer` projects the root explicitly. It reads the embedded v1 schema once to select the properties of nested model objects. Each exported record uses its type name as its `$defs` key. A mismatch between the schema and available properties fails serialization before publication. Source locations contain only file, line and generated status. `toolVersion` identifies the producer. The output directory marker has an independent required `markerVersion` of 1.

## Structured values and XML inheritance

Type references retain tuple element names, containing types, metadata/assembly names, array rank and element type, pointers, native-integer flags, type-parameter identity, and function-pointer return/parameter reference kinds and calling conventions. `Arguments` holds ordinary named-type generic arguments. Array/pointer/function-pointer/tuple components use their dedicated properties so nested components are not duplicated exponentially in JSON. Attribute arguments, field constants and optional parameter defaults retain typed values in addition to display strings. Arrays and typeof references are explicit nodes. Accessors retain parameter metadata, including attributes on the implicit setter value. Generic constraints have both display parts and structured kind/type entries.

XML reading is isolated from symbol extraction. Inheritdoc expands documented overrides/interfaces recursively, follows undocumented intermediate overrides, applies node-selecting XPath, then remaps parameter/type-parameter names by ordinal. Existing local sections take precedence. Invalid expressions, scalar/empty selections, unresolved sources and cycles produce warnings and remain visible as unresolved inheritdoc. XML parsing prohibits DTDs and external entity resolution. Raw XML is retained independently of rendering.

## Regression verification

The executable test suite covers semantic extraction, independent renderer entry points, associated-field attribute targets, XML inheritance/preservation, escaping, link integrity and transaction failures. The installed CLI test checks stdout isolation, filtering, JSON version and implementation exclusion on a standalone project.

CI runs the complete test suite on Linux and Windows. The self-documentation workflow also installs the packaged CLI, documents the solution with all/public visibility, checks links and search coverage, and compares two independent generations byte for byte within each environment.

The `public-reference-html` artifact contains only the HTML directory of the public build. Before packaging, the workflow checks the file list and the search, preview and explorer indexes against the public model. Chrome serves as a client of a local HTTP server mounted under `/codedocs-csharp/` to test relative URLs, lazy-loaded assets and member links. The separate diagnostic archives contain both visibility modes and must not be deployed as a website.

For pushes to main, the Pages workflow calls the CI, self-documentation, browser and interoperability workflows at the same revision. Only the deployment job receives Pages write and OIDC permissions. It waits for all four checks, skips superseded revisions and deploys the verified HTML directory from the Linux build. The same workflow can be run manually on main. Pull requests only produce test artifacts. The example text and configuration live in `docs/reference/`, outside the generator.

## Resolution and build boundaries

Each Analyze call creates a fresh symbol index and diagnostic collection. SymbolIndex uses the assembly identity and documentation ID to locate candidates, then checks the owning compilation for project references. Ambiguous metadata references remain unlinked with CDREF001. Ambiguous documentation IDs generate CDREF002 and remain unresolved. VisibilityPolicy checks enclosing types and explicit interface contracts. File-local types are included only in all mode.

SiteRenderer registers each format with its entry point. OutputTransaction validates the returned paths before committing the snapshot. Directory.Build.props defines the product version. The CLI, analysis metadata, marker and package derive it from the same build.
