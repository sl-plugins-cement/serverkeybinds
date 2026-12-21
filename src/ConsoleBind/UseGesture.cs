namespace ServerKeybinds;

internal sealed class UseGesture
{
    private int _first;
    private float _at;
    internal int Held { get; set; }
    internal bool Sneaking { get; set; }

    internal bool DoubleTap(int action, float now)
    {
        if (_first == action && now - _at <= 0.4f)
        {
            _first = 0;
            return true;
        }
        _first = action;
        _at = now;
        return false;
    }
}
