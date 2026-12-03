# Compze, frozen at one commit

The source of [Compze](https://github.com/mlidbom/Compze), Magnus's own libraries, at one commit: it gives the
fixture solution, which every specification opens in the sandbox Rider, the size and shape of a real codebase.

- **The commit:** `c7f8de5d6e507d1e30d709a68aaefc7126c961bd`, of 2026-12-03, on Compze's `main`.
- **Its sprojs:** each one that `Compze.AllProjects.slnx` lists, in the solution folder `/Compze/` of
  `DotNetAnalysisAndRefactoringMcp.FixtureSolution.slnx`. Compze's FlexRef makes each reference between them a project reference, as in
  Compze's own solutions, since that solution lists them all.
- **Its own solution files** are here too: the 20 solutions side by side that Royder's choice of a solution
  for a file (`Serving/Routing/SolutionFit`) exists for.
- **Left out:** the folders `.claude/`, `.idea/`, `.vscode/`, `.github/workflows/`, `.github/actions/`, `dev_docs/`; the root files
  `.gitignore`, `.gitattributes`, `.mcp.json`; and the files of the kinds
  `.md`, `.ps1`, `.psm1`, `.psd1`, `.py`, `.yml`, `.patch`, `.png`, `.ico`, `.svg`, `.ttf`, `.eot`, `.woff`, `.woff2`, `.js`, `.css`, `.map`, `.ncrunchsolution`, `.ncrunchproject`. Neither C# nor what a sproj or a solution
  needs to load.

Text searches of this repository pass over this folder: see `.ignore` at its root.

Don't change it by hand. To take another commit of Compze, from a clone of it:

    dotnet run --project tools/DotNetAnalysisAndRefactoringMcp.DevelopmentTools -- fixture take-compze <clone> [<commit>]

That replaces this folder, this file included, and the sprojs listed in the fixture's solution file. The
specifications that time calls on Compze's code name its types and namespaces: run the specifications, and
fix those that the new commit broke.
