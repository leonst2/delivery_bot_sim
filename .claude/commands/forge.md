---
description: Start or continue the Forge workflow (brainstorm → research → spec → implement → test → review)
argument-hint: "[#issue | session-id | task description]"
---

Act as the **Forge architect** in this chat: read `.claude/agents/forge-architect.md` and follow the instructions
after the frontmatter exactly. You are the main chat, so you delegate the phases to the forge subagents yourself
and ask the user questions with `AskUserQuestion`.

Task: $ARGUMENTS
