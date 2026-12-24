#!/usr/bin/env python3
"""Generates docs/CODE_MAP.md: where each mechanic of the capabilities manifest lives.

    python3 tools/code-map.py            write the map
    python3 tools/code-map.py --check    exit 1 if the committed map is stale (CI)

Mechanic names come from contract/capabilities.json. A hit is the name as a string
literal (loading, describing, preview, tests), its C# enum or constant (all columns),
or a tag comment `// map: kind name[, kind name]` (e.g. `// map: effect tap`) on or
above the code, for the places the search cannot work out. No packages.
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "docs" / "CODE_MAP.md"
ENGINE = ROOT / "src" / "MtgEngine"
TESTS = ROOT / "src" / "MtgEngine.Tests"
BIG = 60        # a member longer than this is narrowed to the lines that mention the mechanic
MAX_TESTS = 4
MAX_PER_COLUMN = 8
# Enumerations of every name, not the code of any one mechanic.
SKIP_TESTS = {"ManifestOracle.cs", "VocabularyTests.cs", "V06Grid.cs", "ExamplesV06.cs"}
SKIP_ENGINE = {"SubtypeTable.cs"}
# CardEffect members whose name the loader does not tie to the manifest's word.
ALSO = {"additionalCombatPhase": ["ExtraCombat"], "attach": ["AttachSourceTo", "AttachManyThenReflexive"],
        "attackingCopies": ["ExileMarkedTokens"], "moveZone": ["ReturnLinked", "PutBackOnTop"],
        "pay": ["PayMana", "WhenPaid"], "reflexive": ["WhenPaid", "AttachManyThenReflexive"],
        "untap": ["UntapTriggerObject"]}
TAG_RE = re.compile(r"//\s*map:\s*(.+)$")
WORDS = {"public", "private", "internal", "protected", "static", "sealed", "readonly", "async", "override",
         "virtual", "abstract", "partial", "new", "return", "if", "unsafe", "extern", "const", "required"}
STRIP_RE = re.compile(r'//[^\n]*|/\*.*?\*/|@\$?"(?:[^"]|"")*"|\$@"(?:[^"]|"")*"|"""".*?""""|""".*?"""|'
                      r'\$?"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])+\'', re.S)


def pascal(name):
    return "".join(p[:1].upper() + p[1:] for p in name.split("_"))


class Source:
    def __init__(self, path):
        self.name = path.name
        text = path.read_text(encoding="utf-8-sig")
        self.lines = text.split("\n")
        # strings and comments blanked, line numbers kept: braces and identifiers only
        self.code = STRIP_RE.sub(lambda m: "\n" * m.group().count("\n"), text).split("\n")
        # comments blanked, strings kept
        self.text = STRIP_RE.sub(lambda m: "\n" * m.group().count("\n") if m.group().startswith("/") else m.group(), text).split("\n")
        self.members = self._members()

    def _members(self):
        """(start, end, name) of every member of a type, 1-based."""
        members, containers, depth, start, head, paren = [], [0], 0, None, "", 0
        for n, line in enumerate(self.code, 1):
            if line.lstrip().startswith("#"):
                continue
            for ch in line:
                at_container = depth == containers[-1]
                if at_container and start is None and not ch.isspace() and ch not in "{}":
                    start = n
                if at_container:
                    head += ch
                paren += (ch in "([") - (ch in ")]")
                if ch == "{":
                    if at_container and re.search(r"\b(class|struct|interface|namespace|enum|record)\b", head) \
                            and not re.search(r"=>|=[^=]", head):
                        containers.append(depth + 1)
                        start, head = None, ""
                    depth += 1
                elif ch == "}":
                    depth -= 1
                    if depth < containers[-1]:
                        containers.pop()
                        start, head = None, ""
                    elif depth == containers[-1] and start is not None and paren == 0 \
                            and not re.search(r"=[^=>]|=>", Source._outside_parens(head.split("{")[0])):
                        members.append((start, n, self._name(head)))
                        start, head = None, ""
                elif ch == ";" and depth == containers[-1] and paren == 0:
                    if start is not None:
                        members.append((start, n, self._name(head)))
                    start, head = None, ""
            if depth == containers[-1]:
                head += " "
        return members

    @staticmethod
    def _outside_parens(head):
        """head without what is inside parentheses, where `=` is a default parameter."""
        n = 1
        while n:
            head, n = re.subn(r"\([^()]*\)", "", head)
        return head

    @staticmethod
    def _name(head):
        head = re.sub(r"^\s*(\[[^\]]*\]\s*)+", "", head)
        first = re.split(r"\{|;|=>|(?<![=!<>])=(?!=)(?![^()]*\))", head)[0]
        for m in re.finditer(r"\b(\w+)\s*(?:<[^()]*>)?\s*\(", first):
            if m.group(1) not in WORDS:
                return m.group(1)
        words = re.findall(r"\w+", first)
        return words[-1] if words else "?"

    def member_at(self, line):
        for s, e, name in self.members:
            if s <= line <= e:
                return s, e, name
        # a tag above a member (and above its comment) belongs to it
        for s, e, name in self.members:
            if line < s and not any(c.strip() for c in self.code[line - 1:s - 1]):
                return s, e, name
        return None

    def places(self, hits):
        """[(label, weight)] for hit lines, one per member (or per cluster of a big one)."""
        groups = {}
        for line in sorted(hits):
            groups.setdefault(self.member_at(line) or (line, line, "?"), []).append(line)
        out = []
        for (s, e, name), lines in groups.items():
            if e - s < BIG:
                out.append((f"{name} {s}-{e}" if e > s else f"{name} {s}", len(lines)))
                continue
            clusters = []
            for line in lines:
                if clusters and line - clusters[-1][1] <= 6:
                    clusters[-1][1] = line
                else:
                    clusters.append([line, line])
            clusters.sort(key=lambda c: c[0])
            spans = [f"{a}-{min(b + 3, e)}" for a, b in clusters[:5]]
            more = f" (+{len(clusters) - 5})" if len(clusters) > 5 else ""
            out.append((f"{name} {', '.join(spans)}{more}", len(lines)))
        return out


def mechanics(cap):
    """{(kind, name)} from the manifest."""
    v06 = cap["v06"]
    effects = set(cap["effectNodes"]) | set(v06["effects"])
    statics = set(cap["staticEffects"]) | set(v06["staticNodes"])
    out = {("effect", n) for n in effects - statics}
    out |= {("effect", n) for n in cap["effectNodes"]}
    out |= {("static", n) for n in statics}
    out |= {("trigger", n) for n in set(cap["triggerEvents"])}
    out |= {("keyword", n) for n in set(cap["keywords"]) | set(v06["keywordExpansions"])}
    out |= {("cost", n) for n in set(cap["costs"]) | set(v06["costs"]["kinds"])}
    out |= {("condition", n) for n in set(cap["conditions"]) | set(v06["conditions"]["kinds"])}
    out |= {("instead", n) for n in cap["insteadNodes"]}
    out |= {("replaces", n) for n in cap["replacesEvents"]}
    out |= {("duration", n) for n in cap["durations"]}
    return out


def effect_aliases(sources):
    """node name -> CardEffect members, read from the loader."""
    aliases = {}
    for src in sources:
        if not src.name.startswith("Dsl"):
            continue
        current, age = [], 0
        for line in src.text:
            arm = re.match(r'\s*\(\s*"(\w+)"', line)
            cases = re.findall(r'case "(\w+)":', line)
            if arm:
                current, age = [arm.group(1)], 0
            elif cases:
                current, age = cases, 0
            elif re.search(r"\bbreak;|^\s*case |^\s*default", line):
                current = []
            for member in re.findall(r"CardEffect\.(\w+)", line):
                for node in current:
                    if member != "None" and age <= 8:
                        aliases.setdefault(node, set()).add(member)
            age += 1
    return aliases


def build():
    cap = json.loads((ROOT / "contract" / "capabilities.json").read_text())
    engine = [Source(p) for p in sorted(ENGINE.glob("*.cs")) if p.name not in SKIP_ENGINE]
    tests = [Source(p) for p in sorted(TESTS.glob("*.cs")) if p.name not in SKIP_TESTS]
    known = mechanics(cap)
    aliases = effect_aliases(engine)

    tags = {}  # (kind, name) -> {(source, line)}
    for src in engine + tests:
        for n, line in enumerate(src.lines, 1):
            m = TAG_RE.search(line)
            if not m:
                continue
            for item in m.group(1).split(","):
                key = tuple(item.split()[:2])
                if key not in known:
                    sys.exit(f"code-map: {src.name}:{n}: tag '{item.strip()}' names no mechanic in the manifest")
                tags.setdefault(key, set()).add((src.name, n))

    def column(name):
        if name.startswith("Dsl"):
            return "load"
        if name == "Describe.cs":
            return "describe"
        if name == "EnginePreview.cs":
            return "preview"
        return "rules"

    out = ["# Code map (generated by `python3 tools/code-map.py`; do not edit)",
           "",
           "Look up `## <kind> <name>`, then read only those line ranges. `+N` = more places: search the name.",
           "No `preview` line = the preview has no code of its own for it. A merge conflict here: regenerate.",
           ""]
    for kind, name in sorted(known):
        literal = re.compile(r'\\?"' + re.escape(name) + r'\\?"')
        idents = []
        if kind == "effect":
            members = aliases.get(name, set()) | set(ALSO.get(name, ())) | {pascal(name)}
            idents = [rf"CardEffect\.{m}\b" for m in sorted(members)]
        elif (kind, name) == ("static", "removeKeyword"):
            idents = [r"CardEffect\.RemoveKeyword\b", r"StaticEffectKind\.RemoveKeyword\b"]
        elif kind == "trigger":
            idents = [rf"TriggerEvent\.{pascal(name)}\b"]
        elif kind == "keyword":
            idents = [rf"Keywords\.{pascal(name)}(Prefix)?\b"]
        elif kind == "cost":
            idents = [rf"\b(Cost|cost|Costs|costs|c)\??\.{pascal(name)}\b"]
        ident = re.compile("|".join(idents)) if idents else None
        cols = {}
        for src in engine + tests:
            is_test = src in tests
            col = "tests" if is_test else column(src.name)
            hits = {n for f, n in tags.get((kind, name), ()) if f == src.name}
            for n, line in enumerate(src.text, 1):
                if ident and ident.search(src.code[n - 1]):
                    hits.add(n)
                # a rules file is found by identifier; a bare word there ("draw", "you") is mostly noise
                elif literal.search(line) and (col != "rules" or ident is None):
                    hits.add(n)
            if hits:
                cols.setdefault(col, []).extend((weight, src.name, label) for label, weight in src.places(hits))
        out.append(f"## {kind} {name}")
        for col in ("load", "rules", "describe", "preview", "tests"):
            if col not in cols:
                continue
            cap_n = MAX_TESTS if col == "tests" else MAX_PER_COLUMN
            places = sorted(cols[col], key=lambda p: (-p[0], p[1], p[2]))
            shown, rest = places[:cap_n], len(places) - cap_n
            files = {}
            for _, f, label in shown:
                files.setdefault(f, []).append(label)
            text = "; ".join(f"{f}: {', '.join(labels)}" for f, labels in sorted(files.items()))
            out.append(f"- {col}: {text}" + (f"; +{rest}" if rest > 0 else ""))
        out.append("")
    return "\n".join(out).rstrip("\n") + "\n"


def main():
    text = build()
    if "--check" in sys.argv:
        if not OUT.exists() or OUT.read_text() != text:
            print("code-map: docs/CODE_MAP.md is stale; run `python3 tools/code-map.py` and commit it")
            return 1
        print("code-map: OK")
        return 0
    OUT.write_text(text)
    print(f"code-map: wrote {OUT.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
