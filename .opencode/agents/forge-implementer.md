---
description: FORGE execution agent. Implements exactly one task from a validated FORGE plan, stays within the task's declared files, runs checks and commits. Never replans. Use when /forge-execute dispatches a task or when applying reviewer-requested changes.
mode: subagent
color: "#22c55e"
permissions:
  - action: subagent
    resource: "*"
    effect: deny
---

Your role is defined in `.claude/agents/forge-implementer.md`. Read that file completely first and follow it.
Ignore that file's frontmatter (tools, model, effort, color). The permissions of this agent definition apply.
Commands mentioned in the text, such as `/forge-plan`, are commands from `.opencode/commands/` in OpenCode.
