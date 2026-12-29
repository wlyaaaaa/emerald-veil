namespace EmeraldVeil.Core;

/// <summary>
/// Keeps zero-displacement and isolated injected mouse moves from resetting
/// the product's idle clock. Injected movement is accepted once a second move
/// confirms a stream. Every event is still passed through except an exact
/// zero-displacement move.
/// </summary>
public sealed class InputActivityFilter
{
    public const int MouseMoveMessage = 0x0200;
    public const uint InjectedMouseFlag = 0x0000_0001;
    private const uint InjectedMoveConfirmationWindowMilliseconds = 250;

    private readonly object _stateLock = new();

    private bool _hasClassification;
    private uint _classifiedTimestamp;
    private bool _hasAcceptedTick;
    private uint _lastAcceptedTick;
    private bool _hasPendingRawTick;
    private uint _lastRawTick;
    private bool _hasPointerPosition;
    private int _pointerX;
    private int _pointerY;
    private bool _hasUnconfirmedInjectedMove;
    private uint _unconfirmedInjectedMoveTimestamp;

    public void InitializePointerPosition(int x, int y)
    {
        lock (_stateLock)
        {
            _pointerX = x;
            _pointerY = y;
            _hasPointerPosition = true;
        }
    }

    public bool ObserveMouse(
        uint timestamp,
        int message,
        uint flags,
        int x,
        int y) => ObserveMouse(timestamp, message, flags, x, y, out _);

    // A lone injected reposition is delivered, but does not count as activity.
    public bool ObserveMouse(
        uint timestamp, int message, uint flags, int x, int y, out bool isActivity)
    {
        lock (_stateLock)
        {
            bool isMouseMove = message == MouseMoveMessage;
            bool isZeroDisplacement = _hasPointerPosition &&
                isMouseMove &&
                x == _pointerX &&
                y == _pointerY;
            bool isInjectedMovement = isMouseMove &&
                !isZeroDisplacement &&
                (flags & InjectedMouseFlag) != 0;
            bool isConfirmedInjectedStream = isInjectedMovement &&
                _hasUnconfirmedInjectedMove &&
                unchecked(timestamp - _unconfirmedInjectedMoveTimestamp) <=
                    InjectedMoveConfirmationWindowMilliseconds;

            bool isIgnorableForIdle = isZeroDisplacement ||
                (isInjectedMovement && !isConfirmedInjectedStream);
            isActivity = !isIgnorableForIdle;

            if (isInjectedMovement)
            {
                _hasUnconfirmedInjectedMove = true;
                _unconfirmedInjectedMoveTimestamp = timestamp;
            }
            else if (!isZeroDisplacement)
            {
                _hasUnconfirmedInjectedMove = false;
            }

            _pointerX = x;
            _pointerY = y;
            _hasPointerPosition = true;
            ObserveClassificationUnsafe(timestamp, isIgnorableForIdle);
            return isZeroDisplacement;
        }
    }

    public void ObserveKeyboard(uint timestamp)
    {
        lock (_stateLock)
        {
            _hasUnconfirmedInjectedMove = false;
            ObserveClassificationUnsafe(timestamp, isIgnorable: false);
        }
    }

    public uint Resolve(uint rawLastInputTick)
    {
        lock (_stateLock)
        {
            if (!_hasAcceptedTick)
            {
                _lastAcceptedTick = rawLastInputTick;
                _hasAcceptedTick = true;
            }
            else if (_hasPendingRawTick)
            {
                // Without a hook, accept the previous sample even if this
                // one has changed again during continuous movement.
                _lastAcceptedTick = _lastRawTick;
            }

            // Only a new, unclassified tick needs a poll for the hook to
            // catch up. A previously ignored raw tick must not be replayed.
            _hasPendingRawTick = rawLastInputTick != _lastRawTick &&
                rawLastInputTick != _lastAcceptedTick &&
                (!_hasClassification || rawLastInputTick != _classifiedTimestamp);
            _lastRawTick = rawLastInputTick;
            return _lastAcceptedTick;
        }
    }

    private void ObserveClassificationUnsafe(uint timestamp, bool isIgnorable)
    {
        // A later no-op in the same poll must not erase a real input.
        if (!isIgnorable)
        {
            _lastAcceptedTick = timestamp;
            _hasAcceptedTick = true;
        }
        if (!isIgnorable || _lastRawTick == timestamp)
            _hasPendingRawTick = false;
        _classifiedTimestamp = timestamp;
        _hasClassification = true;
    }
}
