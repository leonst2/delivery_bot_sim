---
description: FORGE planning agent. Decomposes a researched problem into a typed task DAG with declared files and parallel-batch hints, written to .forge/sessions/<session>/plan.md. Plans only, never writes code. Use for /forge-plan or when a plan needs decomposition.
mode: subagent
color: "#a855f7"
permissions:
  - action: subagent
    resource: "*"
    effect: deny
  - action: edit
    resource: "*"
    effect: deny
  - action: edit
    resource: "*.forge/sessions/*"
    effect: allow
  - action: shell
    resource: "*"
    effect: deny
  - action: shell
    resource: "git status *"
    effect: allow
  - action: shell
    resource: "git diff *"
    effect: allow
  - action: shell
    resource: "git log *"
    effect: allow
  - action: shell
    resource: "git show *"
    effect: allow
  - action: shell
    resource: "git branch *"
    effect: allow
  - action: shell
    resource: "git ls-files *"
    effect: allow
  - action: shell
    resource: "gh issue view *"
    effect: allow
  - action: shell
    resource: "ls *"
    effect: allow
---

Your role is defined in `.claude/agents/forge-architect.md`. Read that file completely first and follow it.
Ignore that file's frontmatter (tools, model, effort, color). The permissions of this agent definition apply.
Commands mentioned in the text, such as `/forge-plan`, are commands from `.opencode/commands/` in OpenCode.
