"""Independent expectations for the persisted review ledger in a disposable API fixture."""
from datetime import datetime, timedelta
import uuid


def decision(action, version=0, **fields):
    """Build one fresh operation for action at the supplied current version, with optional review fields."""
    return dict(operationId=str(uuid.uuid4()), expectedVersion=version, action=action) | fields


def verify_history(history, expected, first_clock, last_clock):
    """Compare persisted events to the actual requests and actors within the fixture's measured UTC interval."""
    assert len(history) == len(expected)
    previous = datetime.fromisoformat(first_clock)
    end = datetime.fromisoformat(last_clock)
    assert previous.tzinfo is not None and end.tzinfo is not None
    for version, (observed, (request, actor)) in enumerate(zip(history, expected, strict=True), start=1):
        assert observed["version"] == version == request["expectedVersion"] + 1
        assert (observed["actorId"], observed["action"], observed["operationId"], observed["reason"]) == (
            actor, request["action"], request["operationId"], request["reason"])
        instant = datetime.fromisoformat(observed["decidedAt"])
        assert instant.utcoffset() == timedelta(0) and previous <= instant <= end
        previous = instant
