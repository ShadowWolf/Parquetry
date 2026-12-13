# A branch is one commit when its pull request is created

Status: accepted
Date: 2026-12-01

## Context

[The pull request for the "Solution and CI" milestone](https://github.com/ShadowWolf/Parquetry/pull/3)
had seven commits: the change, and one for each round of review that
followed. After merging it, the project owner asked that the commits on a
branch be combined into one, covering all the work, before a pull request is
created.

The rules for commit messages are in `AGENTS.md` and are repeated in the
skill in `.claude/skills/committing`. They were recorded under
[rules for commit messages, pull request descriptions, and issues](0038-rules-for-commits-pull-requests-and-issues.md).

## Options considered

The owner stated the rule. The open point was where to write it:

1. In the saved notes of the AI tool that was asked. Other contributors and
   tools would not see it, and `AGENTS.md` says that tools add no rules of
   their own.
2. In `AGENTS.md` and the skill, as a sixth rule.

## Decision

Option 2. The project owner chose it on 2026-12-01. The rule in `AGENTS.md`
says that the commits on a branch are combined into one before its pull
request is created, and that the message covers the cause, the change, and
what each review found.

One existing rule is reworded to fit. It said that the message of a commit
that answers a review says what the review found. With one commit, the
reviews are answered in the same commit as the change, so the rule now says
that the commit message says what each review found. It keeps a sentence for
a commit that is added later to answer a review.

"Created" is the owner's word. The rule takes it to mean the moment the pull
request is opened on GitHub, as a draft or not. The rules on the review steps
say "submitted" and do not define it.

The owner's request was about the commits that exist when the pull request
is created. The author of the change added one sentence that the owner did
not state: a commit added after the pull request is created, for example to
answer the owner's review, stays a separate commit. A reviewer can then see
what changed since they last looked.

## Consequences

- One commit message carries the cause, the change, and the findings of the
  three review steps, so it is longer than before.
- The commits that were combined no longer exist. A pull request description
  or an issue is written after they are combined and cannot cite their
  hashes.
- The order in which the work was done is not visible in the history. The
  commit message and the pull request description are the record.
- The rule does not say how a pull request is merged on GitHub.
