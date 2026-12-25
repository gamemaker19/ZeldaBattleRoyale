# Allocations

## Overview

- Avoid allocating memory in game engine hot paths (tight loops, every frame, etc), or else GC can kick in and cause stutters especially on lower-end devices
- Avoiding allocations does often make the code a lot more complicated, so use profiling and judgement, take easy wins and avoid toil for little gain, etc. Remember, the advice in this doc only pertains to hot paths. Sometimes even Update() is fine if the bytes allocated are very low and it'd take a herculean effort/refactor to avoid the allocation (profile for more info if unsure).
- Avoiding allocations and supporting multithreaded code (i.e. bot pathfinding) clash hard. Thread safe code loves immutable, constantly recreated structures, which no-alloc code hates. A conscious decision was made to allow the bot pathfinding to allocate ~20k bytes per frame (or else we'd have to resort to overcomplex nonsense like "an object pool that creates object pools"). Do not go significantly above this level.
- Be sure to also avoid allocations in relay server match code, because users can choose to host that embedded in their game client, so allocations here can stutter the host's game simulation too. Again, a budget of ~20k bytes per frame is reasonable

## General allocation avoidance

- Use structs instead of classes if the data within is small. (Good: points, rects. Bad: entire characters/charstates, etc)
  - Keep in mind, even structs can allocate if they implement an interface and you use interface polymorphism on them (via boxing)
  - You can achieve "fake" no-alloc polymorphism with a struct that has inner nullable structs and do null checks to see which "struct" is active
- Avoid lambdas, these tend to allocate
- Avoid params[] in method signature, it allocates
- Returned cached empty list, string, default object if returning a sentinel value

## Avoid list allocations

- Do not use IReadOnlyList as it risks allocations, stick to List or occasionally Array if necessary
- If your list could have a huge amount of results in it (> 100):
  - Instead of a function returning a list, pass in a list as first parameter, and Clear() it at top of method. Callers then pass in lists by ref as needed
  - If a function allocates a list internally but doesn't return it, move it to a cached class instance field of type NoAllocList<T> (see below). Don't use a raw cached List<T> field
- If your list only has like max 16-32 (outside pathological cases):
  - Instead of a function returning a list, use inline arrays and Span<> (see below)

## Choosing a no-alloc pattern

Pick the first one that fits, since each step down is more complex. What decides it is how long the buffer must live and who shares it:

1. Inline arrays / stackalloc (least complex). For a small, bounded buffer used only within one method
   - `Span<IntPoint> corners = [a, b, c, d];` (a collection expression into a Span, which lives on the stack, any T) or `Span<char> buffer = stackalloc char[32];` (unmanaged T only)
   - Can't outlive the method: no fields, no returning it, no crossing an await or capturing it in a lambda
   - Keep it small (tens of elements, not thousands), since it's on the stack
2. NoAllocList with "using" (see below). For a buffer of any size whose use ends within a call stack, i.e. collision results, or one passed down to fill functions
   - One borrower at a time per field, main thread only (or one owner per thread). A second Use() throws, which catches reentrancy
3. An object pool (most complex, last resort). For buffers that must outlive a call stack or that many users need at once, i.e. pathfinding scratch caches used across awaits and worker threads (PathfinderNoAllocObjectPool)
   - Brings locking, and returning objects to the pool, which is easy to get wrong (a missed return leaks, a double return gets an object used twice)
   - Pools are long lived containers, so they can leak too: they keep everything their objects still reference, and only ever grow. Own them in the world or match rather than statically. See "Memory leaks and cleanup" in [performance.md](performance.md#memory-leaks-and-cleanup)

If none fits without contorting the code, allocating is often the right call (see Overview), like the pathfinding allocation budget.

## NoAllocList and "using"

NoAllocList<T> (src/Shared/NoAllocList.cs) wraps a cached List<T> and guards against reentrancy: Use() clears the list and throws if it's already borrowed, so a call stack recursing back into itself (or another thread) fails loudly instead of silently stomping the list mid-iteration.

- Declare it as a readonly field: `readonly NoAllocList<TileCollision> tileCollisions = new(8);`
- Always borrow it with `using var` at the top of the method, then grab the list:
  ```
  using var tileCollisionsContext = tileCollisions.Use();
  List<TileCollision> tileCollisionResults = tileCollisionsContext.list;
  ```
- Name the context `<field>Context`. Never call Use() without `using` - if the context isn't disposed, the next Use() throws
- Keep the context alive until every reader has finished. Don't stash context.list in a field or return it after the using scope ends
- Pass the list down to fill functions (the "pass in a list as first parameter" pattern above) rather than having them borrow the same NoAllocList themselves
- To "return" a list without allocating, have the method return the Context itself (named UseXXX(), i.e. IntRect.UsePoints(), Actor.UseDrawboxTagsToHide()). The caller then owns it with `using var`. Dispose the context in a catch if populating it throws, otherwise it stays borrowed forever:
  ```
  public NoAllocList<IntPoint>.Context UsePoints()
  {
      var context = points.Use();
      try
      {
          PopulatePoints(context.list);
          return context;
      }
      catch
      {
          context.Dispose();
          throw;
      }
  }
  ```

## Avoid string allocations

One common problem is logging. Make sure logging in the hot path, if not gated by some debug-only if statement, doesn't do string allocation or something else

In C#, string concatenation, formatting, replace, etc. will allocate (literals will NOT). To address:

Approach 1: Use StringBuilder
- The DrawText function accepts a StringBuilder, so anywhere that calls this, could use a cached class instance StringBuilder instead of string concatenation every frame

Approach 2: Use StringConcatCache
- Only to be used if StringBuilder is not an option AND the total pool of cache entries is small and well-defined
