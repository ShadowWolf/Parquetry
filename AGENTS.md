# Working rules for this repository

These rules apply to every contributor, human or AI, and to every AI tool used
here. Tool-specific files point to this file or repeat its rules, and add
none of their own. `CLAUDE.md` points to it. A skill is a file of instructions
that Claude Code loads for one kind of task. The skill in
`.claude/skills/committing` repeats the rules for commits, pull requests, and
issues, and adds only the commands for checking a text against them.
`.claude/settings.json` turns off the attribution lines that Claude Code
would otherwise add to commits and pull requests in this repository.

## What this project is

Parquetry is a C# library that writes .NET objects to Parquet files. It is
MIT licensed and will be published on NuGet. The priorities, in order, are
bounded memory use, speed, streaming output, and ease of use.

Read these before changing anything:

- `docs/architecture/README.md` describes how the library is built.
- `docs/adr/README.md` lists the decisions made so far and why.
- `docs/architecture/roadmap.md` lists the order of work.

## Writing

These rules cover everything a person reads: code comments, XML doc comments,
documentation, decision records, commit messages, pull requests, and issues.

1. Write the way an engineer writes to a colleague. Do not use phrasing that
   marks text as machine-written, cliches, or figures of speech you made up.
2. Use plain words. Keep the text as short and as non-technical as the reader
   allows. Explain a term the first time it appears if a new contributor might
   not know it.
3. Do not point to a requirement or decision by an identifier alone. "Per
   ADR 12" or "satisfies R-4.2" tells the reader nothing. Say what the
   requirement or decision is. A title or link may follow.
4. Describe things as they are. Documentation and comments should make sense
   to someone who has not seen the change history. Change history belongs in
   commit messages and pull requests.
5. A comment says what the code beside it does or what it is for, with a
   short reason where the code would otherwise look wrong. This covers doc
   comments and docstrings as well. Leave out measurements, the history of a
   fault, lists of the cases the code could meet, and how other parts of the
   repository behave. Nothing tells the person who changes those parts to
   update the comment. Limits and failure cases that a contributor needs to
   know go in `docs/architecture` or a decision record, and a comment can
   point there.
6. Do not say who made a decision of this project, asked for a change,
   approved it, or reviews it, or on what date. State the decision and the
   reasons for it. The project is the people who work on it. They make
   every decision and do every review, so "the project owner chose", "the
   team decided", and "review by the project owner" add nothing to "it was
   chosen" and "review". A document put forward for review is marked as a
   draft, and does not say whose review it is waiting for.

   The rule does not cover these:

   - What others decided, such as what the Parquet format requires or what
     pyarrow does.
   - A date where a fact can go out of date, such as the version of a tool
     on the day it was run, and the `Date` line of a decision record.
   - The part someone has in the work on one change, where another rule
     depends on it: the writer of a change, its reviewer, the person
     requesting the work. The adversarial review and the clean read each
     need a reviewer of a stated kind, and the record of each says which
     kind did it, for example a separate AI agent.

## Pull requests

Every pull request goes through three steps before it is submitted.

### Adversarial review

Someone who did not write the change tries to find defects in it: wrong
behavior, missed cases, unsafe memory handling, broken compatibility, weak
tests. For AI-written changes, the reviewer is a separate agent or session that
is given the diff and asked to find faults. Each finding is fixed or answered.

### Clean read

A reviewer with no knowledge of the work session reads only the diff and the
pull request description. This can be a person, or an AI agent started fresh
with no prior context. The reviewer reports anything that is unclear,
unexplained, or hard to follow. Those points are fixed in the code, comments,
or description.

### Red testing

Each new or changed test is run against code that lacks the change, or with the
behavior deliberately broken. The test must fail, and it must fail for the
reason it was written to catch. Then the test must pass with the change in
place. A test that has never been seen to fail does not count as red tested.

### Recording the steps

The pull request description has a section for each step. The template in
`.github/pull_request_template.md` provides them. Write what the adversarial
review found and how it was resolved, what the clean read raised, and how each
test was shown to fail.

### Hotfixes and urgent releases

The person requesting the work can waive these steps by stating that the change
is a hotfix or an urgent release. An AI agent must not decide this on its own.
The pull request must then say which steps were skipped.

## Commit messages, pull request descriptions, and issues

These rules are in addition to the writing rules above. The skill in
`.claude/skills/committing` repeats this section word for word. Change both in
the same commit.

### 1. No tool attribution

A commit message, a pull request description, and an issue contain none of
these:

- A link to an AI session, such as a `claude.ai` address.
- A "generated with" footer.
- A `Co-authored-by` line or other trailer that names an AI tool. A trailer is
  a `Name: value` line at the end of a commit message.

Some tools add these lines by default. Leave them out. This rule takes
precedence over the tool's default.

The rule is about attribution lines. The text can still name a tool where the
tool is the subject, for example a review section that says an AI agent did
the review.

### 2. "What this changes" in a pull request description covers cause, change, and expected behavior

- Cause: what made the change necessary, such as a fault, a missing feature,
  or a decision.
- Change: what was changed, in terms a reader of the code or documents would
  recognize.
- Expected behavior: what the library, the build, or a contributor does once
  the change is merged.

### 3. The pull request description is not the only record

Documentation and other information must not exist only in a pull request
description. The design goes in `docs/architecture`, a decision goes in a
decision record, an explanation of code goes in a comment, and the reason for
a change goes in the commit message and the issue. The description can repeat
or summarize these.

The three review steps are recorded in the description, as "Recording the
steps" above says. So that the record is not only there, the commit message
says what each review found, and each issue, where the pull request has any,
says how the change was validated. A commit added later to answer a review
says what that review found.

### 4. No abstract references

Do not refer to a document, an issue, or anything else by a label that the
reader has to look up or count to understand.

- A milestone: use the name the roadmap gives it, or link to it. Write "the
  Encryption milestone", not "milestone 11".
- A requirement: say what it requires, or link to where it is written. Write
  "the core package has no third-party dependencies", not "requirement 3".
- An issue: give its link. On GitHub, `#12` in a pull request description or
  in an issue is a link. In a commit message, write the full address.
- Other things, such as commits and documents: give a commit's hash and a
  document's path or title. Do not write "the fourth commit" or "the record
  above".

### 5. Every pull request after the Documentation milestone has an issue

Documentation is the first milestone in `docs/architecture/roadmap.md`. A pull
request that is part of it does not need an issue. Every other pull request
does, including a later change to the documents.

The issue describes:

- The cause of the change.
- What the change needs to do.
- How the change was validated.
- Any known issues left behind, meaning problems that remain.

A pull request can have more than one issue. Its description links to each
of them. `.github/ISSUE_TEMPLATE/change.md` has the four sections. The last
two can only be written when the work is done, so each issue is completed
before the pull request is submitted.

### 6. A branch is one commit when its pull request is created

Before a pull request is created on GitHub, as a draft or not, the commits
on its branch are combined into one. Its message covers all the work: the
cause, the change, and what each review found.

A commit added after the pull request is created, for example to answer a
review, stays a separate commit. A reviewer can then see what changed since
they last looked.

## Technical rules

- The core package `Parquetry` has no third-party dependencies and no
  `Microsoft.Extensions` dependencies.
- The main code path must work under Native AOT and trimming.
- Every public type and member has an XML doc comment. The build fails without
  one.
- A new architectural decision gets a decision record in `docs/adr` in the
  same pull request.
- Where a choice has to be made about what is written to a file, find out what
  pyarrow writes by running it, and match it unless there is a reason not to.
  Record the reason. `docs/architecture/pyarrow-parity.md` lists the
  comparisons made so far.

## Build and test commands

The build needs the .NET 10 SDK. The reader tests also need Docker. Run the
commands from the root of the repository.

```
dotnet build
dotnet test --project tests/Parquetry.Tests
dotnet test --project tests/Parquetry.Interop.Tests
dotnet format --verify-no-changes
python3 .github/scripts/check_links.py
```

- `dotnet test --project tests/Parquetry.Tests` runs the unit tests.
- `dotnet test --project tests/Parquetry.Interop.Tests` runs the reader tests.
  It builds and starts the reader containers, so the first run takes several
  minutes while Docker downloads the images.
- `dotnet test` with no arguments runs both. `global.json` selects the
  Microsoft.Testing.Platform test runner, and the `--project` option exists
  only with that runner.
- `dotnet format --verify-no-changes` reports C# code that does not follow
  `.editorconfig`. `dotnet format` on its own fixes it.
- `python3 .github/scripts/check_links.py` reports relative links in Markdown
  files that point to a file or heading that does not exist.

Continuous integration runs all of these for every pull request. The
workflow is `.github/workflows/ci.yml`.
