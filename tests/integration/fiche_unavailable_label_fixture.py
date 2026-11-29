"""Two adjacent synthetic scan rows: an ordinary heading and a printed label lacking a verifiable value."""


def scan_rows(selected):
    """Return the two cited rows or the one requested by its row key, without inferring a material."""
    items = []
    for number, label in enumerate(("PAGE ROGNEE", "Article"), 1):
        location = dict(kind="page", page=3, fragment=3, row=number)
        row = dict(kind="source_row", label=label, rowKey=f"page/3/3//{number}", scopeKey=None, locator=location,
                   issues=["unattributed_text"], fields=[dict(field="sourceText", literal=label, normalized=None,
                   unit=None, status="observed", evidence=[dict(locator=location, excerpt=label, cellSource=None)])])
        if number == 2:
            row["unavailableValue"] = dict(label=label)
        if selected is None or selected == row["rowKey"]:
            items.append(row)
    return items
