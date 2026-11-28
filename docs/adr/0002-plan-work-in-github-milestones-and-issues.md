# Plan Work in GitHub Milestones and Issues

## Status

Accepted, 2026-11-28.

## Context

Work is done in Claude Code sessions that start from a cleared context. Each session needs to know what to do, what to read and when it is finished, and the developer needs to see the outcome before a task counts as done.

## Decision

**Work is planned as GitHub milestones and issues, each task sized for one session.**

- A milestone's scope is its description. The order of work is the list in `CLAUDE.md` "Milestones".
- A task names what to read and what finishes it, and carries a type, a model label and an area label.
- A commit ends with `Refs #N`. Claude never closes a task; the developer does, after reading the outcome.
- What a task finds but does not fix is filed as an issue.

## Alternatives

- **A GitHub Project board.** Not chosen: milestones and labels are enough for one developer, and `gh` reads them directly.
- **Plans in a document in the repo.** Not chosen: status would drift from the work, and issues give each task its own history and comments.

## Consequences

- `gh` must be logged in for every session.
- The Task template and the labels are part of the repo's setup.
