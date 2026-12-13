cmake_minimum_required(VERSION 3.24)
project(MirrorDeckNative LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_C_STANDARD 11)

set(FFMPEG_ROOT "" CACHE PATH "FFmpeg 7.1 LGPL install prefix")
set(UXPLAY_ROOT "" CACHE PATH "Pinned checkout of FDH2/UxPlay")

if(NOT EXISTS "${UXPLAY_ROOT}/lib/raop.c")
    message(FATAL_ERROR "Set UXPLAY_ROOT to the pinned UxPlay checkout.")
endif()
if(NOT FFMPEG_ROOT)
    message(FATAL_ERROR "Set FFMPEG_ROOT to the pinned FFmpeg 7.1 install prefix.")
endif()

find_path(FFMPEG_INCLUDE libavcodec/avcodec.h PATHS "${FFMPEG_ROOT}/include" NO_DEFAULT_PATH REQUIRED)
find_library(AVCODEC NAMES avcodec avcodec-61 PATHS "${FFMPEG_ROOT}/lib" "${FFMPEG_ROOT}/bin" NO_DEFAULT_PATH REQUIRED)
find_library(AVFORMAT NAMES avformat avformat-61 PATHS "${FFMPEG_ROOT}/lib" "${FFMPEG_ROOT}/bin" NO_DEFAULT_PATH REQUIRED)
find_library(AVUTIL NAMES avutil avutil-59 PATHS "${FFMPEG_ROOT}/lib" "${FFMPEG_ROOT}/bin" NO_DEFAULT_PATH REQUIRED)
find_library(SWRESAMPLE NAMES swresample swresample-5 PATHS "${FFMPEG_ROOT}/lib" "${FFMPEG_ROOT}/bin" NO_DEFAULT_PATH REQUIRED)

# Build pinned UxPlay core static libraries (GStreamer is NOT used)
set(NO_MARCH_NATIVE ON)
set(UXPLAY_LIB "${UXPLAY_ROOT}/lib")
add_subdirectory("${UXPLAY_LIB}/mdnsd" uxplay_mdnsd)
add_subdirectory("${UXPLAY_LIB}/llhttp" uxplay_llhttp)
add_subdirectory("${UXPLAY_LIB}/playfair" uxplay_playfair)
add_subdirectory("${UXPLAY_LIB}/fairplay_v2" uxplay_fairplay_v2)
add_subdirectory("${UXPLAY_LIB}" uxplay_airplay)
include(airplay/protect-uxplay.cmake)

add_library(MirrorDeck.Native SHARED
    render/video_renderer.cpp
    render/recorder.cpp
    decode/video_decoder.cpp
    audio/audio_engine.cpp
    discovery/dnssd_publisher.cpp
    airplay/socket_guard.cpp
    airplay/airplay_receiver.cpp
    core/mirrordeck_api.cpp
)

set_target_properties(MirrorDeck.Native PROPERTIES PREFIX "")

target_compile_definitions(MirrorDeck.Native PRIVATE
    MIRRORDECK_NATIVE_EXPORTS
    WIN32_LEAN_AND_MEAN
    NOMINMAX
    UNICODE
    _UNICODE
)

target_include_directories(MirrorDeck.Native
    PUBLIC  "${CMAKE_CURRENT_SOURCE_DIR}/include"
    PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}"
    PRIVATE "${FFMPEG_INCLUDE}"
    PRIVATE "${UXPLAY_LIB}"
)

target_link_libraries(MirrorDeck.Native PRIVATE
    airplay
    "${AVFORMAT}"
    "${AVCODEC}"
    "${AVUTIL}"
    "${SWRESAMPLE}"
    d3d11
    dxgi
    d3dcompiler_47
    windowscodecs
    mfplat
    mfreadwrite
    mfuuid
    ole32
    uuid
    dnsapi
    advapi32
    iphlpapi
    ws2_32
    bcrypt
    avrt
    user32
)

if(MINGW)
    # Hardening flags + link-time socket & mDNS wrappers
    target_compile_options(MirrorDeck.Native PRIVATE
        -Wall -Wextra -Wno-unused-parameter
        -fstack-protector-strong
        -D_FORTIFY_SOURCE=2
    )
    target_link_libraries(MirrorDeck.Native PRIVATE ssp)
    target_link_options(MirrorDeck.Native PRIVATE
        -Wl,--dynamicbase
        -Wl,--nxcompat
        -Wl,--high-entropy-va
        -Wl,--wrap=netutils_init_socket
        -Wl,--wrap=mdnsd_start
        -Wl,--wrap=mdnsd_announce
        -Wl,--wrap=mdnsd_goodbye
    )
elseif(MSVC)
    target_compile_options(MirrorDeck.Native PRIVATE /utf-8 /W4 /GS /guard:cf)
    target_link_options(MirrorDeck.Native PRIVATE /DYNAMICBASE /NXCOMPAT /HIGHENTROPYVA /GUARD:CF /CETCOMPAT)
endif()

# Native automated test suite (replay, mid-stream resize, software fallback, A/V sync, TXT parser, loopback AirPlay)
option(MIRRORDECK_BUILD_TESTS "Build native unit and integration tests" ON)
if(MIRRORDECK_BUILD_TESTS)
    find_package(OpenSSL 3 REQUIRED)
    add_executable(MirrorDeck.NativeTests
        "${CMAKE_CURRENT_SOURCE_DIR}/../../tests/native/native_tests.cpp"
        discovery/dnssd_publisher.cpp
    )
    target_compile_definitions(MirrorDeck.NativeTests PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX UNICODE _UNICODE)
    target_include_directories(MirrorDeck.NativeTests PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}"
        "${FFMPEG_INCLUDE}"
    )
    target_link_libraries(MirrorDeck.NativeTests PRIVATE
        MirrorDeck.Native
        OpenSSL::Crypto
        crypt32
        "${AVFORMAT}"
        "${AVCODEC}"
        "${AVUTIL}"
        dnsapi
        advapi32
        iphlpapi
        ws2_32
        user32
        ole32
        uuid
    )

    add_executable(MirrorDeck.FuzzSmoke
        "${CMAKE_CURRENT_SOURCE_DIR}/../../tests/fuzz/fuzz_smoke.cpp"
        discovery/dnssd_publisher.cpp
    )
    target_compile_definitions(MirrorDeck.FuzzSmoke PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX UNICODE _UNICODE)
    target_include_directories(MirrorDeck.FuzzSmoke PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}"
    )
    target_link_libraries(MirrorDeck.FuzzSmoke PRIVATE
        MirrorDeck.Native
        dnsapi
        advapi32
        iphlpapi
        ws2_32
    )
endif()
