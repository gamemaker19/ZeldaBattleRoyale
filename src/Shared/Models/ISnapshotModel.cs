namespace Shared;

// A model that can be snapshotted and restored in place, i.e. so a menu editing it can discard its changes
public interface ISnapshotModel<T>
{
    T Clone();
    bool ValueEquals(T other);
    void CopyFrom(T other);
}
