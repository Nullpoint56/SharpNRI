// L1 — the live resource handles of one device.
//
// Buffers, textures, descriptors, memory, acceleration structures and micromaps are handles: small
// readonly structs that an application creates and destroys while it streams, without a managed
// allocation each. What the classes they replaced kept per object lives here instead, per device:
//
// - a generation per live handle: NRI may hand out the same pointer again once an object is
//   destroyed, so a handle copied before that destroy must not destroy (or report as live) the new
//   object behind the same pointer; a handle is live while the registry holds its pointer with its
//   generation, and Dispose of a stale or second copy is a no-op;
// - the device's live count, which keeps NriDevice.Dispose from running while children exist;
// - which memory a resource was bound into or placed in, so memory refuses to be freed while a
//   resource in it is alive (freeing first leaks it, and on D3D12 fails every later device creation
//   in the process: AGENTS.md: Lifetime). The allocations of one AllocateAndBindMemory call share a
//   group: NRI does not say which resource went into which.
//
// Both tables grow to the working set and are reused after that: a warmed streaming loop allocates
// nothing here. One lock per device; creation and destruction are not per-draw calls.

namespace SharpNRI;

internal sealed unsafe class NriResourceRegistry(NriDevice device)
{
    // Keyed by pointer and generation: NRI never has two live objects at one pointer, but NONE without
    // validation returns the same dummy pointer for every object, and a key with the generation is exact
    // for both. The value is a memory's own group, or a resource's group of the memory it is bound into (0: none).
    private readonly record struct Key(nint Handle, ulong Generation);

    private struct Group
    {
        public int Memories;
        public int Bound;
        public bool Shared; // the allocations of one AllocateAndBindMemory call
    }

    private readonly Dictionary<Key, long> _live = [];
    private readonly Dictionary<long, Group> _groups = [];
    private readonly Lock _lock = new();
    private ulong _nextGeneration;
    private long _nextGroup;

    /// <summary>A new live resource; its generation, which its handle carries.</summary>
    internal ulong Register(void* handle)
    {
        ulong generation;
        lock (_lock)
        {
            generation = ++_nextGeneration;
            _live[new Key((nint)handle, generation)] = 0;
        }
        device.ChildCreated();
        return generation;
    }

    /// <summary>A group for memory allocations: one per allocation, or one per AllocateAndBindMemory call.</summary>
    internal long NewGroup(bool shared)
    {
        lock (_lock)
        {
            var group = ++_nextGroup;
            _groups[group] = new Group { Shared = shared };
            return group;
        }
    }

    /// <summary>A new live memory allocation in <paramref name="group"/>; its generation.</summary>
    internal ulong RegisterMemory(void* handle, long group)
    {
        ulong generation;
        lock (_lock)
        {
            generation = ++_nextGeneration;
            _live[new Key((nint)handle, generation)] = group;
            ref var g = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(_groups, group);
            g.Memories++;
        }
        device.ChildCreated();
        return generation;
    }

    /// <summary>True while the object behind <paramref name="handle"/> is the one <paramref name="generation"/> was given to.</summary>
    internal bool IsLive(void* handle, ulong generation)
    {
        lock (_lock)
            return _live.ContainsKey(new Key((nint)handle, generation));
    }

    /// <summary>Records that a live resource was bound into or placed in a live memory allocation.</summary>
    internal void Bind(void* resource, ulong generation, void* memory, ulong memoryGeneration)
    {
        lock (_lock)
        {
            ref var r = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(_live, new Key((nint)resource, generation));
            if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref r) || !_live.TryGetValue(new Key((nint)memory, memoryGeneration), out var memoryGroup)) return;
            if (r != 0) Unbind(r);
            r = memoryGroup;
            System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(_groups, memoryGroup).Bound++;
        }
    }

    private void Unbind(long group)
    {
        ref var g = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(_groups, group);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref g)) return;
        g.Bound--;
        if (g.Bound == 0 && g.Memories == 0) _groups.Remove(group);
    }

    /// <summary>
    /// Takes a resource off the live table if <paramref name="generation"/> is current, and tells
    /// whether the caller must destroy it (then call <see cref="Destroyed"/>): false for a stale or second copy.
    /// </summary>
    internal bool Release(void* handle, ulong generation)
    {
        lock (_lock)
        {
            if (!_live.Remove(new Key((nint)handle, generation), out var group)) return false;
            if (group != 0) Unbind(group);
        }
        return true;
    }

    /// <summary>
    /// <see cref="Release"/> for memory, which refuses while resources bound into it (or into its
    /// AllocateAndBindMemory call) are alive, before NRI is called.
    /// </summary>
    internal bool ReleaseMemory(void* handle, ulong generation)
    {
        lock (_lock)
        {
            var key = new Key((nint)handle, generation);
            if (!_live.TryGetValue(key, out var group)) return false;
            ref var g = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(_groups, group);
            if (g.Bound > 0 && g.Shared)
            {
                throw new InvalidOperationException(
                    $"NriMemory disposed with {g.Bound} resource(s) of its AllocateAndBindMemory call still alive. NRI does not say which allocation holds which resource, so dispose every resource of the call before any of its allocations.");
            }
            if (g.Bound > 0)
            {
                throw new InvalidOperationException(
                    $"NriMemory disposed with {g.Bound} resource(s) still bound to it. Dispose the buffers, textures, acceleration structures and micromaps bound into or placed in it first.");
            }
            _live.Remove(key);
            g.Memories--;
            if (g.Memories == 0 && g.Bound == 0) _groups.Remove(group);
        }
        return true;
    }

    /// <summary>
    /// After the native Destroy or Free of a handle <see cref="Release"/> or <see cref="ReleaseMemory"/>
    /// gave up: the device counts the child only now, so a concurrent NriDevice.Dispose cannot run
    /// between the two.
    /// </summary>
    internal void Destroyed() => device.ChildDestroyed();

    /// <summary>Resources bound into this memory's group and alive (for tests).</summary>
    internal int BoundResources(void* memory, ulong generation)
    {
        lock (_lock)
        {
            if (!_live.TryGetValue(new Key((nint)memory, generation), out var group)) return 0;
            return _groups.TryGetValue(group, out var g) ? g.Bound : 0;
        }
    }
}
