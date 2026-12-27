# HTML reference design

A snapshot is a static reference for one compilation. The unit of navigation is a type or an individual declared overload. Links resolve only to included symbols. No network service, behavioural inference or call graph is required.

## Reading and navigation

- Overview lists projects and merged namespaces with counts. All types has a separate page. Project links to a namespace preserve the selected project. Direct namespace links show every contributing project.
- A fixed header provides global navigation and search. Contents follows the page, Explorer follows projects, namespaces and types. Each has its own filter. Use a drawer at narrow widths.
- A type page starts with its location, kind, name and base chain, then declaration and documentation before potentially long lists of interfaces or derived types. Keep constraints, attributes, source locations, nested types, summaries, inherited groups and details. Overloads have distinct permanent anchors. Sort within categories by name, arity of the parameter list, parameter types and stable identity.
- Summary and detail filters operate together. Contents stays independent. A link to a hidden member reveals that target without discarding the active filters.
- Uses counts distinct declarations per relationship category, including nested generic arguments. Each count leads to the corresponding section. Method bodies are outside the model. One-level previews supplement normal links.
- Separate hierarchy, alphabetical index, obsolete, constants, extensions, attributes and help views. Omit empty optional sections.

## Interaction and performance

- Use Standard spacing by default. Compact and Comfortable vary whitespace while retaining the same data. The reader can override publisher defaults. Keep readable line lengths for prose and switch to stacked rows on small screens. Support keyboard focus, Escape, light/dark/system, code wrapping and explicit copy actions.
- Keep generated assets local. Only load the global search data on demand. Provide a bounded dropdown and a shareable search page with pagination. The CLI and web client share searchable fields and test cases. Treat invalid or unsupported expressions as errors. Run browser regex queries away from the UI thread with a time limit.
- Generate each relationship index once per snapshot. Do not inline all types or all members into every page. Navigation via ordinary HTML links and access to all visible declarations must work without scripts. Browser preferences are optional and never affect emitted bytes.
- Check file links, anchors, deterministic regeneration, installed-tool assets and real browser interactions. Use synthetic declarations for test input, never sample content in the renderer.
