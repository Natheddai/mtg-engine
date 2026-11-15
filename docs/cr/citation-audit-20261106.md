# CR citation audit against the 2026-11-06 text (ruling 50fa442, Part 1 item 2)

Scope: every `NNN.N[x]` citation in `docs/` (except `docs/archive/` and `docs/cr/`), `src/` code, comments and tests,
`contract/` (except `examples/`), `CLAUDE.md`, `HANDOFF.md`, `CONTRIBUTING.md`. `reports/` and `rulings/` are historical
and were not edited or audited. Method: a script extracted 181 distinct citations; each was looked up in
`MagicCompRules_20261106.txt`; every 700–799 citation and every rule the ruling named was read against the file; the rest
were checked by rule heading against the citing sentence.

**Rules 712–734 (the renumbered block): no file in scope cites any of them.** The renumbering touches only one thing we
rely on, by name: "Handling Illegal Actions" is now **rule 734** (602.2 and 701.9c both point to it). Nothing in scope cited
its old number.

## Findings (one line per changed, missing or wrong citation)

Rows 1–13 were fixed in the citations commit of ruling 7ed61a8 (F2); history files keep the old numbers.

| # | citation | where | finding | correct rule |
|---|---|---|---|---|
| 1 | 115.2a | `Events.cs:99`, 2 more | land play is a special action, not rule 115 (115 = Targets; 115.2a does not exist) | 116.2a |
| 2 | 103.7a | `RuleTests_Turns.cs:5`, 1 more | first-turn draw skip; 103.7 is now Planechase setup | 103.8a |
| 3 | 509.5 | `Engine.cs:1789` | does not exist ("blockers strike back") | 510.1d |
| 4 | 509.2, 509.3 | `Objects.cs:198,211`, `Decisions.cs:75`, `Engine.cs:1619,2074`, `DESIGN.md:57` | pre-Foundations damage-assignment order; 509.2 is now "the active player gets priority", 509.3 is about block triggers. Known (HANDOFF "retire damage-assignment order") | 510.1c–d (current rule has no order) |
| 5 | 702.18 | `DESIGN.md:72,77` | cited as trample; 702.18 is Shroud | 702.19 |
| 6 | 701.7 | `Phase1RevisionTests.cs:169` | cited for destroy; 701.7 is Create | 701.8 |
| 7 | 119.6 | `Engine.cs:2627`, `CheckCard.cs:1066,1109,1120,1134`, `NodeWiringTests.cs:182` | cited for "life loss is not damage"; 119.6 is the 0-life SBA pointer | 119.3 (life loss), 120.3a (damage causes life loss) |
| 8 | 608.2m | `Engine.cs:814` | cited for the spell's last-step move; 608.2m is "keeps resolving if it leaves the stack" | 608.2n |
| 9 | 616.1c | `Effects.cs:650`, `CrossKindInsteadTests.cs:9`, `COMPILER_README.md:123`, `CHANGELOG.md:309`, `DECISIONS.md:61` | cited for sequential application; 616.1c is copy-on-entry | 616.1f |
| 10 | 616.1a | `ReplacementOrder.cs:154` | "affected player (616.1a analog)": the chooser is stated in 616.1 itself; 616.1a is self-replacement first | 616.1 |
| 11 | 605.1b, 117.1c | `DESIGN.md:41` | mana ability "no priority pass": 605.1b is triggered mana abilities, 117.1c is special actions | 605.3b |
| 12 | 116.2c | `DESIGN.md:40` | "special action retains priority": 116.2c is delayed-action special actions | 116.3 |
| 13 | 118.4 | `docs/walkthroughs/2026-11-14-slice-b.md:27` (mine) | cited for paying life; 118.4 is X costs | 118.3b, 119.4 |
| 14 | 605.1a | v0.6 design §3.5, slice-B walkthrough §5 | **text gained a criterion**: "its cost and effect don't move any card to or from a library" (and replacement effects other than self-replacement are ignored). Our derivation must add it | 605.1a |
| 15 | 302.6 / 602.5a | slice-B walkthrough §3 | both exist and agree; the ruling's 302.6 and my 602.5a are the same rule seen from the creature and the ability side | — (confirmed) |
| 16 | 602.2c, 702.5e, 702.92b, 702.151c–e | design §0, slice-B §0 | still absent in 2026-11-06; the docs' "do not exist" statements stay true | — (confirmed absent) |

Confirmed unchanged and correctly cited (sample of the ones the ruling named): 701.9a, 701.21a, 118.3, 119.4, 302.6,
506.4 (still "removed from combat ... if its controller ... changes"), 602.2/602.2a/602.2b, 602.5a–d (602.5e "only as an
instant" is new to our notes, not new to the CR), 605.1a (see 14), 605.2, 605.3a–b, 605.4, 113.7a, 608.2b, 608.2h, 611.2c,
613.7b, 614.15, 616.1, 616.1a–f, 702.2c (text matches the 2026-06-19 wording quoted in the design doc), 704.5f/g/j/m/n/p,
707.10a/b, 702.6a/c/d, 702.92a, 702.151a–b.
