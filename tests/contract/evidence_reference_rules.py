"""Shared shape and location checks for the QA-only evidence contract."""
import re


A1 = r"([A-Z]{1,3})([1-9][0-9]{0,6})"


class ContractError(ValueError):
    """Represent verifier issues that may be printed without including input literals."""


def require(condition, message):
    """Raise a safe issue if condition fails; messages must not include original content."""
    if not condition:
        raise ContractError(message)


def is_text(value):
    """Return whether value is a nonblank string."""
    return isinstance(value, str) and bool(value.strip())


def fields(value, required, optional=()):
    """Check that value is an object with only the required and optional keys."""
    return isinstance(value, dict) and required <= value.keys() <= required | set(optional)


def cell_key(cell):
    """Return a column/row for a validated uppercase A1 cell, or reject out-of-range addresses."""
    match = re.fullmatch(A1, cell)
    require(match is not None, "Invalid A1 cell")
    letters, row = match.groups()
    column = 0
    for char in letters:
        column = 26 * column + ord(char) - ord("A") + 1
    require(column <= 16384 and int(row) <= 1048576, "Cell exceeds XLSX coordinate bounds")
    return column, int(row)


def locator(value, kind):
    """Require an original-format locator; page regions use integer coordinates normalized to 10,000."""
    if kind == "xlsx":
        require(fields(value, {"sheet", "range"}) and is_text(value["sheet"]) and is_text(value["range"]),
                "XLSX requires an original sheet and A1 range")
        cells = value["range"].split(":")
        require(len(cells) in (1, 2), "Invalid A1 range")
        first, last = cell_key(cells[0]), cell_key(cells[-1])
        require(first[0] <= last[0] and first[1] <= last[1], "A1 range starts after its end")
    elif kind == "html":
        require(fields(value, {"line"}) and type(value["line"]) is int and value["line"] > 0,
                "Web snapshots require a one-based saved HTML line")
    else:
        require(fields(value, {"page"}, {"region"}) and type(value["page"]) is int and value["page"] > 0,
                "Page sources require a one-based original page")
        require(kind == "pdf" or value["page"] == 1, "A standalone image has page 1 only")
        if "region" in value:
            box = value["region"]
            require(isinstance(box, list) and len(box) == 4 and all(type(n) is int for n in box)
                    and 0 <= box[0] < box[2] <= 10000 and 0 <= box[1] < box[3] <= 10000,
                    "Page region must be a nonempty rectangle within the original")
