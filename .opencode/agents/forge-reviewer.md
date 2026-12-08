---
description: FORGE review agent. Reviews the diff of one FORGE task against its definition in plan.md and approves or requests changes with file:line references. Never edits code. Use after forge-implementer finishes a task.
mode: subagent
color: "#ef4444"
permissions:
  - action: subagent
    resource: "*"
    effect: deny
  - action: edit
    resource: "*"
    effect: deny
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
  - action: shell
    resource: "unity status *"
    effect: allow
  - action: shell
    resource: "unity command *"
    effect: allow
  - action: shell
    resource: "scripts/check_urdf_sync.sh"
    effect: allow
  - action: shell
    resource: "docker compose *"
    effect: allow
---

Your role is defined in `.claude/agents/forge-reviewer.md`. Read that file completely first and follow it.
Ignore that file's frontmatter (tools, model, effort, color). The permissions of this agent definition apply.
Commands mentioned in the text, such as `/forge-plan`, are commands from `.opencode/commands/` in OpenCode.
