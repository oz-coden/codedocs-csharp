# HTML reference design

A snapshot is a static reference for one compilation. The unit of navigation is a type or an individual declared overload. Links resolve only to included symbols. No network service, behavioural inference or call graph is required.

## Reading and navigation

- Overview lists projects and merged namespaces with counts. All types has a separate page. Project links to a namespace preserve the selected project. Direct namespace links show every contributing project.
- A fixed header provides global navigation and search. Contents follows the page, Explorer follows projects, namespaces and types. Each has its own filter. Use a drawer at narrow widths.
- A type page starts with its location, kind, name and base chain, then declaration and documentation before potentially long lists of interfaces or derived types. Keep constraints, attributes, source locations, nested types, summaries, inherited groups and details. Overloads have distinct permanent anchors. For colliding short parameter types, render namespace-qualified declarations in search, headings and copies while preserving short-name filters. Sort within categories by name, arity of the parameter list, parameter types and stable identity.
- Summary and detail filters operate together. Contents stays independent. A link to a hidden member reveals that target without discarding the active filters.
- Uses counts distinct declarations per relationship category, including nested generic arguments. Each count leads to the corresponding section. Method bodies are outside the model. One-level previews supplement normal links.
- Separate hierarchy, alphabetical index, obsolete, constants, extensions, attributes and help views. Omit empty optional sections.

## Interaction and performance

- Use Standard spacing by default. Compact and Comfortable vary whitespace while retaining the same data. The reader can override publisher defaults. Keep readable line lengths for prose and switch to stacked rows on small screens. Support keyboard focus, Escape, light/dark/system, code wrapping and explicit copy actions.
- Keep generated assets local. Only load the global search data on demand. Provide a bounded dropdown and a shareable search page with pagination. The CLI and web client share searchable fields and test cases. Treat invalid or unsupported expressions as errors. Run browser regex queries away from the UI thread with a time limit.
- Generate each relationship index once per snapshot. Do not inline all types or all members into every page. Navigation via ordinary HTML links and access to all visible declarations must work without scripts. Browser preferences are optional and never affect emitted bytes.
- Check file links, anchors, deterministic regeneration, installed-tool assets and real browser interactions. Use synthetic declarations for test input, never sample content in the renderer.

## Search

The global index covers projects, namespaces, types and members. The CLI returns types and members. Both rank names above signatures and summaries. Each overload is a separate result. Plain text is case insensitive. Use double quotes around phrases. Spaces imply AND. The precedence is NOT, AND, OR, with parentheses for explicit grouping. Use uppercase for operators.

| Fields | Literal comparison |
| --- | --- |
| name, project, namespace, scope, signature, summary, attribute | Substring |
| kind, returns, param, extends, implements | Exact display value. An array matches if any element matches |
| static, async, obsolete, implicit, generated, documented | true or false on declarations. Inapplicable flags on projects and namespaces do not match |

The leading slash starts a regular expression. End with a slash and optionally i for case-insensitive matching. Prefer the common subset of .NET and JavaScript regex syntax. Character classes and Unicode case folding can differ between engines. Lookarounds, backreferences and other advanced constructs are excluded. Limits are 2,048 characters, 128 tokens and 256 characters per pattern. In a browser a worker runs regex queries with a 2.5 second time budget. A host policy that blocks blob workers prevents regex search. The CLI uses the non-backtracking .NET engine.

The type filters also accept namespace-qualified compiler spellings. Constructor return types are absent. Implicit identifies compiler-synthesized declarations, while generated checks source-file origin. On type pages the Origin selector controls the visible rows and details. Use Copy Markdown next to the type to copy visible signatures and summaries, or MD beside a detail to copy one member. Both include the containing type declaration and its resolved XML summary once. Merge nonempty summaries across partial declarations in XML order, removing identical text after whitespace normalization. `documented:false` matches declarations with no nonempty summary of their own after inheritance resolution. A type summary does not mark its members as documented.

Search suggestions show up to eight matches. Enter opens the full search page or the selected result. Search page URLs encode the query, filters and page number. Each page contains up to 40 results. Search data is loaded once per document on first use. Results are selected from the full index in memory.
