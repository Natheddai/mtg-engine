#!/usr/bin/env python3
"""Schema conformance (ruling 9be8fc7 F1b): Draft 2020-12 via `jsonschema`, outside both engine projects (no NuGet).

usage: validate.py <repo-root> <accepted.jsonl>
Every check is fatal on failure and a missing input is a failure, never a skip:
  accepted  every card file the engine ACCEPTED during the suite run (the test runner writes them, one doc per
            line, when MTG_EMIT_ACCEPTED_V06 is set) validates against the schema its schemaVersion names.
            v0.6 and v0.7 carry the known F1 defect ($defs/ability oneOf double match; fixed in v0.8, those two
            files stay published unchanged, I13): a file stamped 0.6/0.7 that fails its stamped schema passes only
            if it validates once that single oneOf is read as anyOf. The count of such files is printed.
  examples  every contract/examples-v06/*.json validates against its stamped schema exactly when
            contract/examples-v06/expected.json says `schemaValid: true` (F2).
  fixture   tests/fixtures/oracle_v06_random.jsonl (the compiler's 2,000 lines): validity against the stamped schema equals
            each line's `schemaValid`; the set of lines invalid even with the F1 fix equals `schemaInvalidAll` in
            oracle_v06_random.expected-diff.json; the engine's published verdict (contract/oracle/verdicts-random-2000.jsonl)
            is unsupported on every one of them.
"""
import copy, json, pathlib, sys
from jsonschema import Draft202012Validator

ROOT = pathlib.Path(sys.argv[1])
F1_DEFECTIVE = {"0.6", "0.7"}
_cache = {}

def schema(mm):
    p = ROOT / "src" / "schema" / f"card-dsl.v{mm}.json"
    if not p.exists():
        raise SystemExit(f"FAIL no schema for schemaVersion {mm} ({p})")
    s = json.loads(p.read_text(encoding="utf-8"))
    Draft202012Validator.check_schema(s)
    return s

def validators(version):
    mm = ".".join(str(version).strip().split(".")[:2])
    if mm not in _cache:
        s = schema(mm)
        fixed = None
        if mm in F1_DEFECTIVE:
            fixed = copy.deepcopy(s)
            ab = fixed["$defs"]["ability"]
            ab["anyOf"] = ab.pop("oneOf")
            fixed = Draft202012Validator(fixed)
        _cache[mm] = (Draft202012Validator(s), fixed, mm)
    return _cache[mm]

def check(doc):
    """(ok, f1_only, first_error)"""
    v, fixed, mm = validators(doc["schemaVersion"])
    errs = sorted(v.iter_errors(doc), key=lambda e: list(e.absolute_path))
    if not errs:
        return True, False, None
    if fixed is not None and fixed.is_valid(doc):
        return True, True, None
    return False, False, errs[0].message[:200] + " @" + "/".join(map(str, errs[0].absolute_path))

fails = []
def fail(msg):
    fails.append(msg)

def accepted(path):
    p = pathlib.Path(path)
    if not p.exists() or p.stat().st_size == 0:
        raise SystemExit(f"FAIL accepted-card export missing or empty: {p}")
    lines = p.read_text(encoding="utf-8").splitlines()
    f1 = 0
    for ln in lines:
        doc = json.loads(ln)
        ok, only_f1, err = check(doc)
        f1 += only_f1
        if not ok:
            fail(f"engine-accepted card {doc['cards'][0].get('id')} @{doc['schemaVersion']} is schema-invalid: {err}")
    print(f"conformance: {len(lines)} engine-accepted v0.6+ card files; {f1} stamped 0.6/0.7 pass only with the F1 fix")

def examples():
    d = ROOT / "contract" / "examples-v06"
    exp_p = d / "expected.json"
    if not exp_p.exists():
        raise SystemExit(f"FAIL missing {exp_p}")
    exp = json.loads(exp_p.read_text(encoding="utf-8"))
    files = sorted(p for p in d.glob("*.json") if p.name != "expected.json")
    if len(files) != len(exp) or not files:
        fail(f"examples-v06: {len(files)} files vs {len(exp)} expected entries")
    for p in files:
        doc = json.loads(p.read_text(encoding="utf-8"))
        ok, _, err = check(doc)
        want = exp.get(p.name, {}).get("schemaValid")
        if ok != want:
            fail(f"example {p.name}: schemaValid {ok}, expected {want} ({err})")
    print(f"conformance: {len(files)} examples-v06 files")

def fixture():
    fx = ROOT / "tests" / "fixtures" / "oracle_v06_random.jsonl"
    exp = json.loads((ROOT / "tests" / "fixtures" / "oracle_v06_random.expected-diff.json").read_text(encoding="utf-8"))
    ver = {}
    for ln in (ROOT / "contract" / "oracle" / "verdicts-random-2000.jsonl").read_text(encoding="utf-8").splitlines():
        r = json.loads(ln); ver[r["n"]] = r["verdict"]
    lines = [json.loads(ln) for ln in fx.read_text(encoding="utf-8").splitlines()]
    if len(lines) != 2000 or len(ver) != 2000:
        fail(f"fixture: {len(lines)} lines, {len(ver)} published verdicts (want 2000 each)")
    invalid_all, f1_only = set(), 0
    for r in lines:
        v, fixed, _ = validators(r["file"]["schemaVersion"])
        stamped_ok = v.is_valid(r["file"])
        if stamped_ok != r["schemaValid"]:
            fail(f"fixture n={r['n']}: schemaValid {stamped_ok} against the stamped schema, the fixture says {r['schemaValid']}")
        ok_fixed = stamped_ok or (fixed is not None and fixed.is_valid(r["file"]))
        f1_only += (ok_fixed and not stamped_ok)
        if not ok_fixed:
            invalid_all.add(r["n"])
            if ver.get(r["n"], {}).get("supported"):
                fail(f"fixture n={r['n']}: schema-invalid but the engine's verdict is supported")
    listed = set(exp["schemaInvalidAll"]["n"])
    if listed != invalid_all:
        fail(f"fixture: schemaInvalidAll differs from the computed set ({len(listed ^ invalid_all)} lines)")
    print(f"conformance: fixture {len(lines)} lines; schemaValid agrees on all; {len(invalid_all)} invalid even with the F1 fix "
          f"(engine rejects all); {f1_only} invalid only because of F1")

accepted(sys.argv[2])
examples()
fixture()
for m in fails[:25]:
    print("FAIL", m)
if fails:
    print(f"SCHEMA-CONFORMANCE: {len(fails)} FAILURE(S)")
    sys.exit(1)
print("SCHEMA-CONFORMANCE: ALL PASS")
