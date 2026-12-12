"""Minimal reader for KSP/ModuleManager config files: nodes with names (and MM selectors) and key = value pairs."""
import re


class Node:
    def __init__(self, name):
        self.name = name
        self.values = []   # (key, value)
        self.nodes = []

    def get(self, key, default=None):
        for k, v in self.values:
            if k == key:
                return v
        return default

    def find_all(self, pred):
        for n in self.nodes:
            if pred(n):
                yield n
            yield from n.find_all(pred)


def parse(text):
    text = re.sub(r"//[^\n]*", "", text)
    root = Node("root")
    stack = [root]
    pending = None
    for raw in text.splitlines():
        line = raw.strip()
        while line:
            if line.startswith("{"):
                node = Node(pending or "")
                stack[-1].nodes.append(node)
                stack.append(node)
                pending = None
                line = line[1:].strip()
            elif line.startswith("}"):
                if len(stack) > 1:
                    stack.pop()
                line = line[1:].strip()
            else:
                m = re.match(r"([^={}]*?)\s*=\s*([^{}]*)", line)
                if m and "=" in line.split("{")[0]:
                    key = m.group(1).strip()
                    stack[-1].values.append((key, m.group(2).strip()))
                    line = line[m.end():].strip()
                else:
                    m = re.match(r"([^{}]+)", line)
                    pending = m.group(1).strip()
                    line = line[m.end():].strip()
    return root


def load(path):
    with open(path, encoding="utf-8-sig") as f:
        return parse(f.read())
