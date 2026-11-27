"""Static extractor: reads gloom's pytest files as text (ast.parse only, nothing is imported or run)
and writes the scenarios plus their expected answers as JSON, for the C# golden tests.

usage: python -I extract_gloom_scenarios.py <tests dir> <out dir>
"""
import ast
import json
import sys
from pathlib import Path

WIDTH, HEIGHT = 16, 7
SIZE = WIDTH * HEIGHT


def literal(node):
    """Like ast.literal_eval, plus set() / frozenset() / empty calls."""
    if isinstance(node, ast.Call) and isinstance(node.func, ast.Name) and node.func.id in ("set", "frozenset", "list", "tuple"):
        if not node.args:
            return set() if node.func.id in ("set", "frozenset") else ([] if node.func.id == "list" else ())
        inner = literal(node.args[0])
        return set(inner) if node.func.id in ("set", "frozenset") else inner
    if isinstance(node, ast.Set):
        return {freeze(literal(e)) for e in node.elts}
    if isinstance(node, ast.Dict):
        return {freeze(literal(k)): literal(v) for k, v in zip(node.keys, node.values)}
    if isinstance(node, ast.Tuple):
        return tuple(literal(e) for e in node.elts)
    if isinstance(node, ast.List):
        return [literal(e) for e in node.elts]
    if isinstance(node, ast.UnaryOp) and isinstance(node.op, ast.USub):
        return -literal(node.operand)
    return ast.literal_eval(node)


def freeze(value):
    if isinstance(value, list):
        return tuple(freeze(v) for v in value)
    if isinstance(value, set):
        return frozenset(freeze(v) for v in value)
    return value


def jsonable(value):
    """Sets become sorted lists, tuple keys become 'a,b' strings (an empty tuple is '')."""
    if isinstance(value, dict):
        return {key_text(k): jsonable(v) for k, v in value.items()}
    if isinstance(value, (set, frozenset)):
        items = [jsonable(v) for v in value]
        return sorted(items, key=lambda x: json.dumps(x, sort_keys=True))
    if isinstance(value, (list, tuple)):
        return [jsonable(v) for v in value]
    return value


def key_text(key):
    if isinstance(key, tuple):
        return ",".join(str(k) for k in key)
    return str(key)


def scenario_from(func):
    if "assert_answers(" not in ast.unparse(func):
        print('skipped (not a scenario test):', func.name)
        return None
    monster = None
    figures, contents, initiatives = {}, {}, {}
    walls = []
    aoe = []
    answer = None
    for stmt in func.body:
        if isinstance(stmt, ast.Assign):
            target = stmt.targets[0]
            if isinstance(target, ast.Name) and target.id == "m":
                call = stmt.value
                monster = {kw.arg: literal(kw.value) for kw in call.keywords}
            elif isinstance(target, ast.Tuple):
                continue  # figures,contents,initiatives,walls = init_test()
            elif isinstance(target, ast.Subscript):
                value = literal(stmt.value)
                inner = target.value
                if isinstance(inner, ast.Subscript):  # walls[a][b]
                    assert inner.value.id == "walls", ast.dump(target)
                    walls.append([literal(inner.slice), literal(target.slice)])
                else:
                    name = inner.id if isinstance(inner, ast.Name) else inner.attr
                    index = literal(target.slice)
                    if name == "figures":
                        figures[index] = value
                    elif name == "contents":
                        contents[index] = value
                    elif name == "initiatives":
                        initiatives[index] = value
                    elif name == "aoe":
                        assert value is True
                        aoe.append(index)
                    else:
                        raise SystemExit(f"{func.name}: unknown target {name}")
            else:
                raise SystemExit(f"{func.name}: unknown assign {ast.dump(stmt)[:120]}")
        elif isinstance(stmt, ast.Expr) and isinstance(stmt.value, ast.Call) and getattr(stmt.value.func, "id", "") == "assert_answers":
            answer = literal(stmt.value.args[5])
        elif isinstance(stmt, (ast.Expr, ast.Pass)):
            continue
        else:
            raise SystemExit(f"{func.name}: unknown statement {type(stmt).__name__} line {stmt.lineno}")
    if answer is None:
        print('skipped (assert commented out):', func.name)
        return None
    assert monster is not None, func.name
    keys, destinations, attacks_or_aoe, focuses, dests_unused, sightlines = answer
    return {
        "name": func.name,
        "monster": monster,
        "figures": {str(k): v for k, v in sorted(figures.items())},
        "contents": {str(k): v for k, v in sorted(contents.items())},
        "initiatives": {str(k): v for k, v in sorted(initiatives.items())},
        "walls": walls,
        "aoe": sorted(aoe),
        "answerKeys": jsonable(keys),
        "answerAoePattern": jsonable(destinations),
        "answerAttackLocations": jsonable(attacks_or_aoe),
        "answerFocus": jsonable(focuses),
    }


def main():
    tests_dir, out_dir = Path(sys.argv[1]), Path(sys.argv[2])
    out_dir.mkdir(parents=True, exist_ok=True)
    for name, rule in (("test_Frosthaven.py", 0), ("test_Gloomhaven.py", 1), ("test_JOTL.py", 2)):
        tree = ast.parse((tests_dir / name).read_text(encoding="utf-8"))
        scenarios = [s for s in (scenario_from(f) for f in tree.body if isinstance(f, ast.FunctionDef) and f.name.startswith("test_")) if s]
        target = out_dir / f"{name[5:-3].lower()}.json"
        with open(target, "w", encoding="utf-8", newline="\n") as handle:
            json.dump({"rule": rule, "width": WIDTH, "height": HEIGHT, "scenarios": scenarios}, handle, indent=1)
            handle.write("\n")
        print(name, len(scenarios), "scenarios ->", target)


main()
