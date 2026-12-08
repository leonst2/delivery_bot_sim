---
description: 'Dispatch a validated FORGE plan: process batches in dependency order, implement and review every task.'
---

Read `.claude/commands/forge-execute.md` completely and carry out its instructions.
Ignore that file's frontmatter (argument-hint, allowed-tools, disable-model-invocation).
Wherever it says `$ARGUMENTS`, the value is: $ARGUMENTS

In OpenCode, subagents run as background sessions: start the subagent and wait for its report before the next step. Never poll.
