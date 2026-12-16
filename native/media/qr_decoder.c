// Unmodified ISC-licensed quirc sources, compiled as C11 in a single unit.
// Suppress only their C integer narrowing, signed comparisons and unused
// callback argument diagnostics. Lefty's own sources retain /W4 /WX.
#pragma warning(push)
#pragma warning(disable: 4018 4100 4244 4389 4457)
#include "quirc/quirc.c"
#include "quirc/identify.c"
#include "quirc/decode.c"
#include "quirc/version_db.c"
#pragma warning(pop)
