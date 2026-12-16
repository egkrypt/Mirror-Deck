cmake_minimum_required(VERSION 3.22.1)
project(mirrordeck_airplay LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_C_STANDARD 11)

add_library(mirrordeck_airplay SHARED
    native_stub.cpp
)

target_compile_options(mirrordeck_airplay PRIVATE
    -Wall
    -Wextra
    -fstack-protector-strong
)

target_compile_definitions(mirrordeck_airplay PRIVATE
    _FORTIFY_SOURCE=2
    MIRRORDECK_TV_VERSION="1.2.0-beta.2"
)

find_library(log-lib log REQUIRED)
target_link_libraries(mirrordeck_airplay PRIVATE ${log-lib})
