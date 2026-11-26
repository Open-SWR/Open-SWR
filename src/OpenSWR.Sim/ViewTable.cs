using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace OpenSWR.Sim;

/// <summary>
/// The frozen side views by (object, side), plus an index per (container, side) of the objects whose view is parented
/// to that container. The index follows every add, replace and remove here and every Parent write of a view held here
/// (the view tells its table). It is not saved: a load adds the views again and so rebuilds it. Enumeration is the
/// plain table's, in its order.
/// </summary>
public sealed class ViewTable : IReadOnlyDictionary<(GameObject, Owner), View>
{
    readonly Dictionary<(GameObject, Owner), View> _views = [];
    readonly Dictionary<(GameObject Parent, Owner Side), List<GameObject>> _byParent = [];

    /// <summary>The view of an object for a side; setting replaces it and updates the parent index.</summary>
    public View this[(GameObject, Owner) key]
    {
        get => _views[key];
        set
        {
            if (_views.TryGetValue(key, out View? old))
            {
                Detach(old);
            }

            _views[key] = value;
            Attach(value, key);
        }
    }

    /// <summary>Removes a view and its parent index entry; false when there is none.</summary>
    public bool Remove((GameObject, Owner) key)
    {
        if (!_views.Remove(key, out View? old))
        {
            return false;
        }

        Detach(old);
        return true;
    }

    /// <summary>
    /// The objects whose side view is parented to the container, in no fixed order; readers sort or test each one.
    /// </summary>
    public IReadOnlyList<GameObject> ParentedTo(GameObject parent, Owner side) => _byParent.TryGetValue((parent, side),
        out List<GameObject>? list) ? list : [];

    /// <summary>Number of views.</summary>
    public int Count => _views.Count;
    /// <summary>The (object, side) keys.</summary>
    public IEnumerable<(GameObject, Owner)> Keys => _views.Keys;
    /// <summary>The views.</summary>
    public IEnumerable<View> Values => _views.Values;
    /// <summary>True when a view exists for the key.</summary>
    public bool ContainsKey((GameObject, Owner) key) => _views.ContainsKey(key);
    /// <summary>Looks up the view of a key.</summary>
    public bool TryGetValue((GameObject, Owner) key, [MaybeNullWhen(false)] out View value) => _views.TryGetValue(key,
        out value);
    /// <summary>Enumerates the views of the plain table.</summary>
    public Dictionary<(GameObject, Owner), View>.Enumerator GetEnumerator() => _views.GetEnumerator();
    IEnumerator<KeyValuePair<(GameObject, Owner), View>> IEnumerable<KeyValuePair<(
        GameObject, Owner), View>>.GetEnumerator() => _views.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _views.GetEnumerator();

    void Attach(View view, (GameObject Object, Owner Side) key)
    {
        if (view.Table is not null)
        {
            throw new InvalidOperationException("A view belongs to one table entry only.");
        }

        (view.Table, view.Entry) = (this, key);
        if (view.Parent is { } parent)
        {
            Add(parent, key);
        }
    }

    void Detach(View view)
    {
        if (view.Parent is { } parent)
        {
            Take(parent, view.Entry);
        }

        view.Table = null;
    }

    /// <summary>A held view's parent changed (called by its Parent setter).</summary>
    internal void Moved(View view, GameObject? old)
    {
        if (old is not null)
        {
            Take(old, view.Entry);
        }

        if (view.Parent is { } parent)
        {
            Add(parent, view.Entry);
        }
    }

    void Add(GameObject parent, (GameObject Object, Owner Side) key)
    {
        if (!_byParent.TryGetValue((parent, key.Side), out List<GameObject>? list))
        {
            _byParent[(parent, key.Side)] = list = [];
        }

        list.Add(key.Object);
    }

    void Take(GameObject parent, (GameObject Object, Owner Side) key)
    {
        List<GameObject> list = _byParent[(parent, key.Side)];
        list.Remove(key.Object);
        if (list.Count == 0)
        {
            _byParent.Remove((parent, key.Side));
        }
    }

    /// <summary>
    /// Check for tests and benchmark runs: the index against a full scan of the table (same objects per container and
    /// side), keys unique within each container, and every indexed object's live state already set (so no reader's
    /// first look decides it). Returns the differences, empty when all hold.
    /// </summary>
    public List<string> CheckIndex()
    {
        var errors = new List<string>();
        var scan = new Dictionary<(GameObject, Owner), List<GameObject>>();
        foreach (((GameObject o, Owner side), View? v) in _views)
        {
            if (v.Parent is { } p)
            {
                if (!scan.TryGetValue((p, side), out List<GameObject>? list))
                {
                    scan[(p, side)] = list = [];
                }

                list.Add(o);
                if (o.LiveSides is null && o is not ManufacturingManager)
                {
                    errors.Add($"{side} view of {o.Ref}: live state not set");
                }
            }
        }

        foreach (((GameObject p, Owner side), List<GameObject>? list) in scan)
        {
            IReadOnlyList<GameObject> indexed = ParentedTo(p, side);
            if (indexed.Count != list.Count || !list.ToHashSet().SetEquals(indexed))
            {
                errors.Add($"{side} views parented to {p.Ref}: index {indexed.Count}, scan {list.Count}");
            }

            if (list.Select(o => o.Key).Distinct().Count() != list.Count)
            {
                errors.Add($"{side} views parented to {p.Ref}: repeated key");
            }
        }
        foreach (((GameObject p, Owner side), List<GameObject>? list) in _byParent)
        {
            if (!scan.ContainsKey((p, side)))
            {
                errors.Add($"{side} views parented to {p.Ref}: {list.Count} in the index, none in the table");
            }
        }

        return errors;
    }
}
