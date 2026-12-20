# Documents state a decision and not who made it

Status: accepted
Date: 2026-12-20

## Context

Decision records, architecture pages, pull request descriptions, and issues
in this project had sentences that said who made a decision or asked for a
change, and on what date. Examples are that the project owner chose an
option on a given day, that the author of a change settled a detail while
building it, and that a detail had not been put to the owner as a question.
Eighteen decision records had such sentences. The roadmap gave "Review by
the project owner" as the way its Documentation milestone is checked.

The project is the people who work on it. They make every decision and do
every review. "The project owner chose it" therefore says no more than "it
was chosen", and "review by the project owner" says no more than "review".
A text written as if the project and its people were two things makes the
reader take in a distinction that does not exist.

## Options considered

1. Keep the sentences, and write new documents the same way.
2. Leave them out of pull request descriptions and issues only.
3. Leave them out of every document, and correct the existing records.

## Decision

Option 3. `AGENTS.md` has a sixth writing rule: a document does not say who
made a decision of this project, asked for a change, approved it, or reviews
it, or on what date. It states the decision and the reasons for it.

- A document put forward for review is marked as a draft, and does not say
  whose review it is waiting for. A decision record written before its
  decision is made has the status `draft`.
- The rule is about this project's decisions. A document still says what
  others decided, such as what the Parquet format requires or what pyarrow
  does.
- A date is still given where a fact can go out of date, such as the
  version of a tool on the day it was run. A decision record keeps its
  `Date` line.
- A document still names the part someone has in the work on one change,
  where another rule depends on it: the writer of a change, its reviewer,
  the person requesting the work. The adversarial review and the clean read
  each need a reviewer of a stated kind, either someone who did not write
  the change or an agent started with no knowledge of the work. The record
  of each, in the pull request description, the commit message, and the
  issue, says which kind did it.

Eighteen records were corrected. The first is
[decisions and architecture are documented in the repository](0022-documentation.md)
and the last is
[an encoder is chosen for each column by a factory](0048-encoder-chosen-per-column-by-a-factory.md).
No decision in them changed. Where a sentence gave a reason by saying who
wanted something, the record now gives the reason itself, or says that it
gives none. The README of this folder allows a correction to an accepted
record.

## Consequences

- A record does not show which of its details were set before the work
  started and which were settled while the change was built. Each is a
  decision of the project once its pull request is merged.
- A detail that is open to change says so in its own words. The record on
  [formatting, links, and dependency updates](0042-formatting-links-and-dependency-updates.md)
  says that its three C# style rules can be changed.
- The example in `AGENTS.md` for a commit added after a pull request is
  created is "to answer a review", with no mention of whose review.
- The [roadmap](../architecture/roadmap.md) says that the Documentation
  milestone is checked by a review of the documents, and that each open
  question is decided before the milestone it affects.
- The pull request template asks what kind of reviewer did the adversarial
  review, not who.
- The rule that the person requesting the work can waive the review steps
  for a hotfix stays as it is. It names a part in the work on one change,
  and the rule that an AI agent cannot waive the steps depends on it.
