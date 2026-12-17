// Stand-in libclrjit.so for Harmony on Linux, where the game links the JIT statically and exports nothing.
// The loader finds the JIT object and passes it in with torpediaml_set_jit.
static void* jit;

void torpediaml_set_jit(void* p) { jit = p; }

void* getJit(void) { return jit; }
