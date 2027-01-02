cmake_minimum_required(VERSION 3.24)

if(POLICY CMP0091)
    cmake_policy(SET CMP0091 NEW)
endif()

project(StelloCpp VERSION 7.0.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

option(STELLO_ABORT_EXCEPTIONS "Use C++ exception unwinding for Abort instead of Result<T, Abort>" ON)
option(STELLO_SANITIZE "Enable ASan + UBSan runtime checks" OFF)
option(STELLO_BUILD_SHARED "Build the stello_engine shared C ABI library" ON)
option(STELLO_BUILD_CLI "Build the stello-cpp CLI benchmark executable" ON)
option(STELLO_BUILD_TESTS "Build the Stello C++ test executable" ON)
option(STELLO_BUILD_WASM "Build the WebAssembly engine module (Emscripten)" OFF)
option(STELLO_WASM_THREADS "Build multi-threaded WebAssembly engine with pthreads" OFF)
option(STELLO_PGO_GENERATE "Build Clang instrumentation-PGO training binary" OFF)
option(STELLO_EMIT_MAP "Emit linker map files for post-link ISA containment audits" ON)
set(STELLO_PGO_USE "" CACHE FILEPATH "Optional path to merged .profdata for Clang PGO")
set(STELLO_WASM_OUT_DIR "" CACHE PATH "Optional output directory for stello_wasm.js and stello_wasm_bg.wasm")

if(WIN32)
    if(STELLO_SANITIZE)
        set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>DLL")
    else()
        set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
    endif()
endif()

get_filename_component(STELLO_REPO_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/.." ABSOLUTE)
set(STELLO_PARITY_DATA_DIR "${CMAKE_CURRENT_SOURCE_DIR}/tests/data" CACHE PATH "Path to C++ parity fixture data directory")
get_filename_component(_stello_parity_data_dir "${STELLO_PARITY_DATA_DIR}" ABSOLUTE)
set(STELLO_EVAL_BIN "${STELLO_REPO_ROOT}/Stello.Net/Book/stello-eval.bin" CACHE FILEPATH "Path to embedded stello-eval.bin")
if(NOT EXISTS "${STELLO_EVAL_BIN}")
    message(FATAL_ERROR "Cannot find embedded evaluation weights at: ${STELLO_EVAL_BIN}")
endif()

set(STELLO_EMBEDDED_EVAL_CPP "${CMAKE_CURRENT_BINARY_DIR}/generated/embedded_eval.cpp")
file(MAKE_DIRECTORY "${CMAKE_CURRENT_BINARY_DIR}/generated")

add_custom_command(
    OUTPUT "${STELLO_EMBEDDED_EVAL_CPP}"
    COMMAND "${CMAKE_COMMAND}"
        "-DINPUT=${STELLO_EVAL_BIN}"
        "-DOUTPUT=${STELLO_EMBEDDED_EVAL_CPP}"
        -P "${CMAKE_CURRENT_SOURCE_DIR}/cmake/embed_eval.cmake"
    DEPENDS "${STELLO_EVAL_BIN}" "${CMAKE_CURRENT_SOURCE_DIR}/cmake/embed_eval.cmake"
    VERBATIM
    COMMENT "Generating embedded_eval.cpp from stello-eval.bin"
)

add_library(stello_warnings INTERFACE)
if(CMAKE_CXX_COMPILER_ID MATCHES "Clang|GNU")
    target_compile_options(stello_warnings INTERFACE -Wall -Wextra -Wpedantic)
elseif(MSVC)
    target_compile_options(stello_warnings INTERFACE /W4 /permissive- /utf-8 /EHsc)
endif()

if(MSVC AND NOT EMSCRIPTEN AND CMAKE_SYSTEM_PROCESSOR MATCHES "^(AMD64|amd64|x86_64|X86_64)$")
    # Apply /GL per-target on baseline code only, never on /arch:AVX2 or /arch:AVX512 TUs.
    # Otherwise MSVC /LTCG inlines AVX2/AVX-512 callees into baseline STELLO_TIER_DISPATCH
    # callers (hoisting VEX/EVEX instructions before CPUID checks) or emits D9025 override warnings.
    set(_stello_msvc_gl_release OFF)
    if(CMAKE_CXX_FLAGS_RELEASE MATCHES "(^| )/GL([^\\-]|$)")
        string(REGEX REPLACE "(^| )/GL( |$)" " " CMAKE_CXX_FLAGS_RELEASE "${CMAKE_CXX_FLAGS_RELEASE}")
        set(_stello_msvc_gl_release ON)
    endif()
endif()

add_library(stello_core_config INTERFACE)
target_include_directories(stello_core_config INTERFACE "${CMAKE_CURRENT_SOURCE_DIR}/src")
target_compile_definitions(stello_core_config INTERFACE
    STELLO_ABORT_EXCEPTIONS=$<BOOL:${STELLO_ABORT_EXCEPTIONS}>
)
if(WIN32 AND CMAKE_CXX_COMPILER_ID MATCHES "Clang" AND CMAKE_SYSTEM_PROCESSOR MATCHES "AMD64|x86_64" AND NOT EMSCRIPTEN)
    # MSVC <atomic> tags _Atomic_storage with gnu::target("cx16"); without -mcx16 Clang keeps
    # 1-byte relaxed loads out-of-line on every leaf evaluation instead of folding to movb.
    target_compile_options(stello_core_config INTERFACE -mcx16)
endif()
if(WIN32)
    target_link_libraries(stello_core_config INTERFACE advapi32) # the privilege calls of large_pages.cpp
endif()
if(NOT WIN32 AND NOT EMSCRIPTEN)
    find_package(Threads REQUIRED)
    target_link_libraries(stello_core_config INTERFACE Threads::Threads)
endif()

# Split stello_core into OBJECT libraries so baseline objects are ALWAYS passed to the linker
# before ISA-specialized objects (patterns_bmi2, search_v3, search_v4). With a static archive,
# on-demand member loading can pull search_v4 first and cause shared linkonce_odr COMDATs
# (e.g. endgame::bits::legal_moves, flips, std::*) to resolve to AVX-512 copies.
add_library(stello_core_base OBJECT
    "${STELLO_EMBEDDED_EVAL_CPP}"
    src/core/board.cpp
    src/core/cpu.cpp
    src/core/large_pages.cpp
    src/eval/gzip.cpp
    src/eval/patterns.cpp
    src/eval/weights.cpp
    src/endgame/last.cpp
    src/endgame/search.cpp
    src/endgame/stable.cpp
    src/search/engine.cpp
    src/search/ordering.cpp
    src/search/search_portable.cpp
    src/search/table.cpp
    src/search/ybwc.cpp
)
target_link_libraries(stello_core_base PRIVATE stello_core_config stello_warnings)
set_target_properties(stello_core_base PROPERTIES POSITION_INDEPENDENT_CODE ON)
if(_stello_msvc_gl_release)
    target_compile_options(stello_core_base PRIVATE $<$<CONFIG:Release>:/GL>)
endif()

add_library(stello_core_isa OBJECT
    src/eval/patterns_bmi2.cpp
    src/search/search_v3.cpp
    src/search/search_v4.cpp
)
target_link_libraries(stello_core_isa PRIVATE stello_core_config stello_warnings)
set_target_properties(stello_core_isa PROPERTIES POSITION_INDEPENDENT_CODE ON)

if(NOT EMSCRIPTEN AND CMAKE_SYSTEM_PROCESSOR MATCHES "^(AMD64|amd64|x86_64|X86_64)$")
    if(CMAKE_CXX_COMPILER_ID MATCHES "Clang|GNU")
        set_source_files_properties(src/eval/patterns_bmi2.cpp PROPERTIES
            COMPILE_OPTIONS "-mbmi2"
        )
        set_source_files_properties(src/search/search_v3.cpp PROPERTIES
            COMPILE_OPTIONS "-mavx2;-mbmi;-mbmi2;-mpopcnt;-mlzcnt;-msse4.2;-mno-avx512f"
        )
        set_source_files_properties(src/search/search_v4.cpp PROPERTIES
            COMPILE_OPTIONS "-mavx512f;-mavx512vl;-mavx512cd;-mavx512dq;-mavx512bw;-mgfni;-mavx2;-mbmi;-mbmi2;-mpopcnt;-mlzcnt;-msse4.2;-mprefer-vector-width=256"
        )
    elseif(MSVC)
        if(_stello_msvc_gl_release)
            set_source_files_properties(src/eval/patterns_bmi2.cpp PROPERTIES
                COMPILE_OPTIONS "$<$<CONFIG:Release>:/GL>"
            )
        endif()
        set_source_files_properties(src/search/search_v3.cpp PROPERTIES
            COMPILE_OPTIONS "/arch:AVX2"
        )
        set_source_files_properties(src/search/search_v4.cpp PROPERTIES
            COMPILE_OPTIONS "/arch:AVX512;/vlen=256"
        )
    endif()
endif()

add_library(stello_core INTERFACE)
target_link_libraries(stello_core INTERFACE stello_core_config)
target_sources(stello_core INTERFACE
    $<TARGET_OBJECTS:stello_core_base>
    $<TARGET_OBJECTS:stello_core_isa>
)

if(NOT EMSCRIPTEN AND CMAKE_CXX_COMPILER_ID MATCHES "Clang")
    if(STELLO_PGO_GENERATE)
        add_compile_options(-fprofile-instr-generate)
        add_link_options(-fprofile-instr-generate)
    elseif(NOT "${STELLO_PGO_USE}" STREQUAL "")
        get_filename_component(_stello_pgo_prof "${STELLO_PGO_USE}" ABSOLUTE)
        add_compile_options("-fprofile-instr-use=${_stello_pgo_prof}" -Wno-profile-instr-out-of-date -Wno-profile-instr-unprofiled)
        add_link_options("-fprofile-instr-use=${_stello_pgo_prof}")
    endif()
endif()

function(stello_enable_map tgt)
    if(STELLO_EMIT_MAP AND NOT EMSCRIPTEN AND CMAKE_SYSTEM_PROCESSOR MATCHES "^(AMD64|amd64|x86_64|X86_64)$")
        if(WIN32)
            if(CMAKE_CXX_COMPILER_ID MATCHES "Clang")
                target_link_options(${tgt} PRIVATE "-Wl,/MAP:$<TARGET_FILE:${tgt}>.map")
            elseif(MSVC)
                target_link_options(${tgt} PRIVATE "/MAP:$<TARGET_FILE:${tgt}>.map")
            endif()
        elseif(UNIX AND NOT APPLE)
            # The audit matches mangled names; ld.lld writes demangled ones by default.
            target_link_options(${tgt} PRIVATE "-Wl,--no-demangle" "-Wl,-Map=$<TARGET_FILE:${tgt}>.map")
        endif()
    endif()
endfunction()

if(STELLO_BUILD_SHARED AND NOT EMSCRIPTEN)
    add_library(stello_engine SHARED
        src/ffi/stello_ffi.cpp
        $<TARGET_OBJECTS:stello_core_base>
        $<TARGET_OBJECTS:stello_core_isa>
    )
    set_target_properties(stello_engine PROPERTIES
        OUTPUT_NAME "stello_engine"
    )
    target_link_libraries(stello_engine PRIVATE stello_core_config stello_warnings)
    target_compile_definitions(stello_engine PRIVATE STELLO_BUILDING_DLL)
    if(_stello_msvc_gl_release)
        target_compile_options(stello_engine PRIVATE $<$<CONFIG:Release>:/GL>)
    endif()
    stello_enable_map(stello_engine)
endif()

if(STELLO_BUILD_CLI AND NOT EMSCRIPTEN)
    add_executable(stello-cpp
        src/cli/main.cpp
        src/cli/bench.cpp
        src/cli/capture.cpp
        $<TARGET_OBJECTS:stello_core_base>
        $<TARGET_OBJECTS:stello_core_isa>
    )
    target_link_libraries(stello-cpp PRIVATE stello_core_config stello_warnings)
    if(_stello_msvc_gl_release)
        target_compile_options(stello-cpp PRIVATE $<$<CONFIG:Release>:/GL>)
    endif()
    stello_enable_map(stello-cpp)
endif()

if(EMSCRIPTEN AND STELLO_BUILD_WASM)
    add_executable(stello_wasm
        src/wasm/protocol.cpp
        src/wasm/threads.cpp
        src/wasm/wasm_exports.cpp
        $<TARGET_OBJECTS:stello_core_base>
        $<TARGET_OBJECTS:stello_core_isa>
    )
    set_target_properties(stello_wasm PROPERTIES
        OUTPUT_NAME "stello_wasm_bg"
        SUFFIX ".wasm"
    )
    target_link_libraries(stello_wasm PRIVATE stello_core_config stello_warnings)
    target_compile_options(stello_core_config INTERFACE -fwasm-exceptions -msimd128)
    target_compile_options(stello_wasm PRIVATE -msimd128)

    set(_stello_wasm_exports
        "-Wl,--export=_initialize"
        "-Wl,--export=stello_wasm_version"
        "-Wl,--export=stello_wasm_threaded"
        "-Wl,--export=stello_wasm_alloc"
        "-Wl,--export=stello_wasm_free"
        "-Wl,--export=stello_wasm_result_ptr"
        "-Wl,--export=stello_wasm_result_len"
        "-Wl,--export=stello_wasm_init"
        "-Wl,--export=stello_wasm_search"
        "-Wl,--export=stello_wasm_idle_threads"
        "-Wl,--export=stello_wasm_pool_worker"
    )

    if(STELLO_WASM_THREADS)
        target_compile_options(stello_core_config INTERFACE -pthread)
        target_compile_options(stello_wasm PRIVATE -pthread)
        target_link_options(stello_wasm PRIVATE
            -pthread
            -fwasm-exceptions
            -msimd128
            -sSTANDALONE_WASM=1
            --no-entry
            -sSTACK_SIZE=2MB
            -sALLOW_MEMORY_GROWTH=1
            -sMAXIMUM_MEMORY=2GB
            -sINITIAL_MEMORY=32MB
            -Wno-pthreads-mem-growth
            ${_stello_wasm_exports}
            "-Wl,--export=stello_wasm_record_main"
            "-Wl,--export=stello_wasm_boot_lock_ptr"
            "-Wl,--export=stello_wasm_boot_stack_top"
            "-Wl,--export=stello_wasm_worker_prepare"
        )
    else()
        target_link_options(stello_wasm PRIVATE
            -fwasm-exceptions
            -msimd128
            -sSTANDALONE_WASM=1
            --no-entry
            -sSTACK_SIZE=2MB
            -sALLOW_MEMORY_GROWTH=1
            -sMAXIMUM_MEMORY=2GB
            -sINITIAL_MEMORY=16MB
            ${_stello_wasm_exports}
        )
    endif()

    if(NOT "${STELLO_WASM_OUT_DIR}" STREQUAL "")
        get_filename_component(_stello_wasm_out "${STELLO_WASM_OUT_DIR}" ABSOLUTE)
        file(MAKE_DIRECTORY "${_stello_wasm_out}")
        add_custom_command(
            OUTPUT "${_stello_wasm_out}/stello_wasm_bg.wasm"
            COMMAND "${CMAKE_COMMAND}" -E copy_if_different
                "$<TARGET_FILE:stello_wasm>"
                "${_stello_wasm_out}/stello_wasm_bg.wasm"
            DEPENDS stello_wasm "$<TARGET_FILE:stello_wasm>"
            VERBATIM
        )
        add_custom_command(
            OUTPUT "${_stello_wasm_out}/stello_wasm.js"
            COMMAND "${CMAKE_COMMAND}" -E copy_if_different
                "${CMAKE_CURRENT_SOURCE_DIR}/src/wasm/stello_wasm.js"
                "${_stello_wasm_out}/stello_wasm.js"
            DEPENDS "${CMAKE_CURRENT_SOURCE_DIR}/src/wasm/stello_wasm.js"
            VERBATIM
        )
        add_custom_target(stello_wasm_stage ALL DEPENDS
            "${_stello_wasm_out}/stello_wasm_bg.wasm"
            "${_stello_wasm_out}/stello_wasm.js"
        )
    else()
        add_custom_target(stello_wasm_stage DEPENDS stello_wasm)
    endif()
endif()

enable_testing()
if(STELLO_BUILD_TESTS AND NOT EMSCRIPTEN)
    # Keep baseline test objects in an OBJECT library placed BEFORE stello_core_isa, and compile
    # the AVX2/AVX-512 test TUs as direct sources of stello_tests (which CMake/Ninja links LAST)
    # so baseline test COMDATs (TestFailure, std::vector<TestCase>, std::filesystem, etc.) always prevail.
    add_library(stello_tests_base OBJECT
        tests/test_main.cpp
        tests/parity_tests.cpp
        tests/search_tests.cpp
        tests/threads_tests.cpp
        tests/wasm_protocol_tests.cpp
        src/wasm/protocol.cpp
        src/cli/bench.cpp
        src/cli/capture.cpp
    )
    target_include_directories(stello_tests_base PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    target_link_libraries(stello_tests_base PRIVATE stello_core_config stello_warnings)
    if(_stello_msvc_gl_release)
        target_compile_options(stello_tests_base PRIVATE $<$<CONFIG:Release>:/GL>)
    endif()
    target_compile_definitions(stello_tests_base PRIVATE
        STELLO_REPO_ROOT="${STELLO_REPO_ROOT}"
        STELLO_PARITY_DATA_DIR="${_stello_parity_data_dir}"
    )
    if(TARGET stello_engine)
        target_sources(stello_tests_base PRIVATE tests/ffi_tests.cpp)
        target_compile_definitions(stello_tests_base PRIVATE STELLO_USE_DLL)
    endif()

    add_executable(stello_tests
        $<TARGET_OBJECTS:stello_tests_base>
        $<TARGET_OBJECTS:stello_core_base>
        $<TARGET_OBJECTS:stello_core_isa>
        tests/bits_avx2_tests.cpp
        tests/bits_avx512_tests.cpp
    )
    if(NOT EMSCRIPTEN AND CMAKE_SYSTEM_PROCESSOR MATCHES "^(AMD64|amd64|x86_64|X86_64)$")
        if(CMAKE_CXX_COMPILER_ID MATCHES "Clang|GNU")
            set_source_files_properties(tests/bits_avx2_tests.cpp PROPERTIES
                COMPILE_OPTIONS "-mavx2;-mbmi;-mbmi2;-mpopcnt;-mlzcnt;-msse4.2;-mno-avx512f"
            )
            set_source_files_properties(tests/bits_avx512_tests.cpp PROPERTIES
                COMPILE_OPTIONS "-mavx512f;-mavx512vl;-mavx512cd;-mavx512dq;-mavx512bw;-mgfni;-mavx2;-mbmi;-mbmi2;-mpopcnt;-mlzcnt;-msse4.2;-mprefer-vector-width=256"
            )
        elseif(MSVC)
            set_source_files_properties(tests/bits_avx2_tests.cpp PROPERTIES
                COMPILE_OPTIONS "/arch:AVX2"
            )
            set_source_files_properties(tests/bits_avx512_tests.cpp PROPERTIES
                COMPILE_OPTIONS "/arch:AVX512;/vlen=256"
            )
        endif()
    endif()
    target_include_directories(stello_tests PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    target_link_libraries(stello_tests PRIVATE stello_core_config stello_warnings)
    target_compile_definitions(stello_tests PRIVATE
        STELLO_REPO_ROOT="${STELLO_REPO_ROOT}"
        STELLO_PARITY_DATA_DIR="${_stello_parity_data_dir}"
    )
    if(TARGET stello_engine)
        target_link_libraries(stello_tests PRIVATE stello_engine)
        target_compile_definitions(stello_tests PRIVATE STELLO_USE_DLL)
    endif()
    stello_enable_map(stello_tests)

    add_test(NAME stello_tests COMMAND stello_tests)
    if(TARGET stello-cpp)
        add_test(NAME stello_cli_version COMMAND stello-cpp version)
        add_test(NAME stello_cli_microbench COMMAND stello-cpp microbench --repeats 100 --warmup 10)
    endif()

    if(STELLO_EMIT_MAP AND CMAKE_SYSTEM_PROCESSOR MATCHES "^(AMD64|amd64|x86_64|X86_64)$")
        find_package(Python3 COMPONENTS Interpreter QUIET)
        find_program(STELLO_LLVM_OBJDUMP NAMES llvm-objdump HINTS "C:/Program Files/LLVM/bin")
        if(Python3_FOUND)
            add_test(
                NAME stello_isa_checker
                COMMAND "${Python3_EXECUTABLE}" "${CMAKE_CURRENT_SOURCE_DIR}/tests/check_isa_containment_tests.py"
            )
        endif()
        if(Python3_FOUND AND STELLO_LLVM_OBJDUMP)
            set(_stello_isa_mode "portable")
            set(_stello_all_cxx_flags "${CMAKE_CXX_FLAGS} ${CMAKE_CXX_FLAGS_RELEASE} ${CMAKE_CXX_FLAGS_RELWITHDEBINFO}")
            if(_stello_all_cxx_flags MATCHES "-march=native")
                set(_stello_isa_mode "zmm-only")
            elseif(_stello_all_cxx_flags MATCHES "/arch:AVX2")
                set(_stello_isa_mode "avx2-native")
            endif()
            set(_stello_isa_args
                "${CMAKE_CURRENT_SOURCE_DIR}/cmake/check_isa_containment.py"
                "--mode" "${_stello_isa_mode}"
                "--objdump" "${STELLO_LLVM_OBJDUMP}"
            )
            if(TARGET stello_engine)
                list(APPEND _stello_isa_args "--target" "$<TARGET_FILE:stello_engine>:$<TARGET_FILE:stello_engine>.map")
            endif()
            if(TARGET stello-cpp)
                list(APPEND _stello_isa_args "--target" "$<TARGET_FILE:stello-cpp>:$<TARGET_FILE:stello-cpp>.map")
            endif()
            list(APPEND _stello_isa_args "--target" "$<TARGET_FILE:stello_tests>:$<TARGET_FILE:stello_tests>.map")
            add_test(
                NAME stello_isa_containment
                COMMAND "${Python3_EXECUTABLE}" ${_stello_isa_args}
            )
        endif()
    endif()
endif()

if(WIN32 AND STELLO_SANITIZE AND CMAKE_CXX_COMPILER_ID MATCHES "Clang")
    execute_process(
        COMMAND "${CMAKE_CXX_COMPILER}" -print-resource-dir
        OUTPUT_VARIABLE STELLO_CLANG_RESOURCE_DIR
        OUTPUT_STRIP_TRAILING_WHITESPACE
    )
    set(STELLO_ASAN_DLL "${STELLO_CLANG_RESOURCE_DIR}/lib/windows/clang_rt.asan_dynamic-x86_64.dll")
    if(EXISTS "${STELLO_ASAN_DLL}")
        foreach(stello_tgt IN ITEMS stello-cpp stello_tests stello_engine)
            if(TARGET ${stello_tgt})
                add_custom_command(TARGET ${stello_tgt} POST_BUILD
                    COMMAND "${CMAKE_COMMAND}" -E copy_if_different
                        "${STELLO_ASAN_DLL}"
                        "$<TARGET_FILE_DIR:${stello_tgt}>/clang_rt.asan_dynamic-x86_64.dll"
                    VERBATIM
                )
            endif()
        endforeach()
    endif()
endif()
