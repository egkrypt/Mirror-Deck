cmake_minimum_required(VERSION 3.24)
project(MirrorDeckUxPlayProbe LANGUAGES C CXX)

set(UXPLAY_ROOT "" CACHE PATH "Pinned checkout of FDH2/UxPlay")
if(NOT EXISTS "${UXPLAY_ROOT}/lib/raop.c")
    message(FATAL_ERROR "Set UXPLAY_ROOT to the pinned UxPlay checkout")
endif()

set(NO_MARCH_NATIVE ON)
set(UXPLAY_LIB "${UXPLAY_ROOT}/lib")
# Link the upstream mDNS objects to satisfy UxPlay's symbols for this build probe.
# The executable never starts the responder or opens a receiver socket.
add_subdirectory("${UXPLAY_LIB}/mdnsd" mdnsd)
add_subdirectory("${UXPLAY_LIB}/llhttp" llhttp)
add_subdirectory("${UXPLAY_LIB}/playfair" playfair)
add_subdirectory("${UXPLAY_LIB}/fairplay_v2" fairplay_v2)
add_subdirectory("${UXPLAY_LIB}" airplay)

add_executable(MirrorDeck.UxPlayProbe probe.cpp)
target_compile_features(MirrorDeck.UxPlayProbe PRIVATE cxx_std_20)
target_include_directories(MirrorDeck.UxPlayProbe PRIVATE "${UXPLAY_LIB}")
target_link_libraries(MirrorDeck.UxPlayProbe PRIVATE airplay)

if(MINGW)
    target_sources(MirrorDeck.UxPlayProbe PRIVATE loopback.cpp)
    target_link_options(MirrorDeck.UxPlayProbe PRIVATE
        -Wl,--wrap=netutils_init_socket -Wl,--wrap=mdnsd_start
        -Wl,--wrap=mdnsd_announce -Wl,--wrap=mdnsd_goodbye)
endif()
