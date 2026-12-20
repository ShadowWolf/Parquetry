# Documents state a decision and not who made it

Status: accepted
Date: 2026-12-20

## Context

Decision records, pull request descriptions, and issues in this project had
sentences that said who made a decision or asked for a change, and on what
date. Examples are that the project owner chose an option on a given day,
that the author of a change settled a detail while building it, and that a
detail had not been put to the owner as a question. Eighteen decision
records had such sentences.

Decisions in this project are made by its owner. A sentence that says so
tells the reader nothing new, and the reader has to get past it to reach
the decision.

## Options considered

1. Keep the sentences, and write new documents the same way.
2. Leave them out of pull request descriptions and issues only.
3. Leave them out of every document, and correct the existing records.

## Decision

Option 3. `AGENTS.md` has a sixth writing rule: a document does not say who
made a decision, asked for a change, or approved it, or on what date. It
states the decision and the reasons for it.

- A date is still given where a fact can go out of date, such as the
  version of a tool on the day it was run.
- A decision record keeps its `Date` line.
- The rule is about decisions. A sentence that says who does a step of a
  procedure is not covered. The rules on the review steps still say that
  the person requesting the work can waive them, and a pull request
  description still says who did each review.

Eighteen records were corrected. The first is
[decisions and architecture are documented in the repository](0022-documentation.md)
and the last is
[an encoder is chosen for each column by a factory](0048-encoder-chosen-per-column-by-a-factory.md).
No decision in them changed. Where a sentence gave a reason by saying who
wanted something, the record now gives the reason itself, or says that it
gives none. The README of this folder allows a correction to an accepted
record.

## Consequences

- A record does not show which of its details were asked for and which were
  settled while the change was built. Each is a decision of the project
  once its pull request is merged.
- A detail that is open to change says so in its own words. The record on
  [formatting, links, and dependency updates](0042-formatting-links-and-dependency-updates.md)
  says that its three C# style rules can be changed.
- The example in `AGENTS.md` for a commit added after a pull request is
  created is "to answer a review", with no mention of whose review.
