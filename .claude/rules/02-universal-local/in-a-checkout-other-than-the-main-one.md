# Working in a linked worktree

The main checkout is `C:\Dev\resharper-mcp`. Others are git worktrees of it, such as a haigent's (see the user-level rule
on starting a haigent in Cloyt): under `C:\Dev\_worktrees\resharper-mcp\`, or, made before 2026-12-23, under
`C:\Dev\resharper-mcp.worktrees\`. In one of those:

- **Deploy nothing.** `everyday deploy`, `everyday rollback` and `everyday rollback-plugin` change the Royder that
  every hsession on the machine uses, Magnus's Riders included: from a worktree, they would put work nobody has
  reviewed there. A change is done when it is committed on the checkout's branch, with the specifications passing.
  The aigent that handed you the work reviews and merges it. Only royder-head, in the main checkout, merges
  into `main` and deploys.
- **There is one sandbox Rider, taken in turns.** The specifications, `sandbox install` and `sandbox start` work from
  your checkout, with its build, but wait while another checkout's run or experiment holds the sandbox turn. Stop the
  sandbox when you are done with it (`sandbox stop`): it holds gigabytes, and from `sandbox start` on, the turn.
- **Target your checkout in the Royder call itself.** For a file operation, pass the absolute path in your
  worktree. For a symbol by name or a solution-wide operation, pass your worktree's absolute
  `ReSharperMcp.sln` path as `solutionName`. This applies to edits too. Royder opens that checkout on
  demand when desktop Rider is closed. `list_solutions` shows which solutions are already open.
- **JetBrains' own `rider` MCP server:** use none of its editing tools. Which of Rider's open solutions it acts on
  hasn't been checked.
