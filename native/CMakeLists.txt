cmake_minimum_required(VERSION 3.20)
project(argeus_sha256 LANGUAGES CXX)

add_library(argeus_sha256 src/sha256.cpp src/bitcoin_work.cpp)
target_include_directories(argeus_sha256 PUBLIC include)
target_compile_features(argeus_sha256 PUBLIC cxx_std_17)

if(MSVC)
    target_compile_options(argeus_sha256 PRIVATE /W4 /WX /permissive-)
else()
    target_compile_options(argeus_sha256 PRIVATE -Wall -Wextra -Wpedantic -Werror)
endif()

enable_testing()
add_executable(argeus_sha256_tests tests/sha256_tests.cpp)
target_link_libraries(argeus_sha256_tests PRIVATE argeus_sha256)
add_test(NAME argeus_sha256_tests COMMAND argeus_sha256_tests)
