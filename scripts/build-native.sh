#!/bin/bash

# Build SQLite native libraries for all platforms
# This script builds the native SQLite libraries with the required optimizations and features

set -e

# Configuration
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
SQLITE_SRC_DIR="$PROJECT_ROOT/sqlite-src-3510000"
NATIVE_DIR="$PROJECT_ROOT/native"
BUILD_DIR="$PROJECT_ROOT/build"

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
NC='\033[0m' # No Color

log() {
    echo -e "${GREEN}[$(date +'%Y-%m-%d %H:%M:%S')] $1${NC}"
}

warn() {
    echo -e "${YELLOW}[WARN] $1${NC}"
}

error() {
    echo -e "${RED}[ERROR] $1${NC}"
    exit 1
}

# Check dependencies
check_dependencies() {
    log "Checking build dependencies..."
    
    case "$(uname -s)" in
        Linux*)
            command -v gcc >/dev/null 2>&1 || error "GCC is required but not installed"
            command -v make >/dev/null 2>&1 || error "Make is required but not installed"
            ;;
        Darwin*)
            command -v clang >/dev/null 2>&1 || error "Clang is required but not installed"
            command -v make >/dev/null 2>&1 || error "Make is required but not installed"
            ;;
        CYGWIN*|MINGW*|MSYS*)
            command -v cl.exe >/dev/null 2>&1 || error "Visual Studio C++ compiler is required"
            ;;
        *)
            error "Unsupported operating system: $(uname -s)"
            ;;
    esac
    
    log "Dependencies check passed"
}

# Prepare build environment
prepare_build() {
    log "Preparing build environment..."
    
    # Clean previous builds
    rm -rf "$BUILD_DIR" "$NATIVE_DIR"
    mkdir -p "$BUILD_DIR" "$NATIVE_DIR"
    
    # Verify SQLite source exists
    if [[ ! -d "$SQLITE_SRC_DIR" ]]; then
        error "SQLite source directory not found at $SQLITE_SRC_DIR"
    fi
    
    log "Build environment prepared"
}

# Build for Linux
build_linux() {
    log "Building SQLite for Linux x64..."
    
    cd "$SQLITE_SRC_DIR"
    
    # Configure SQLite with all features enabled
    CFLAGS="-O3 -DNDEBUG -DSQLITE_ENABLE_FTS3 -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 \
            -DSQLITE_ENABLE_JSON1 -DSQLITE_ENABLE_RTREE -DSQLITE_ENABLE_GEOPOLY \
            -DSQLITE_ENABLE_SESSION -DSQLITE_ENABLE_PREUPDATE_HOOK -DSQLITE_ENABLE_STAT4 \
            -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_UUID -DSQLITE_ENABLE_COLUMN_METADATA \
            -DSQLITE_SECURE_DELETE -DSQLITE_ENABLE_MEMORY_MANAGEMENT -DSQLITE_ENABLE_API_ARMOR \
            -fPIC -shared"
    
    LDFLAGS="-shared -Wl,-soname,libsqlite3.so"
    
    # Build
    make clean || true
    ./configure --enable-all --disable-static --enable-shared $CONFIGURE_FLAGS
    make -j$(nproc) sqlite3
    
    # Create output directory
    mkdir -p "$NATIVE_DIR/runtimes/linux-x64/native"
    
    # Copy built library
    cp sqlite3 "$NATIVE_DIR/runtimes/linux-x64/native/"
    
    # Create symbolic link for versioning
    cd "$NATIVE_DIR/runtimes/linux-x64/native"
    ln -sf sqlite3 libsqlite3.so
    
    log "Linux build completed"
}

# Build for macOS
build_macos() {
    log "Building SQLite for macOS x64..."
    
    cd "$SQLITE_SRC_DIR"
    
    # Configure SQLite for macOS
    CFLAGS="-O3 -DNDEBUG -DSQLITE_ENABLE_FTS3 -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 \
            -DSQLITE_ENABLE_JSON1 -DSQLITE_ENABLE_RTREE -DSQLITE_ENABLE_GEOPOLY \
            -DSQLITE_ENABLE_SESSION -DSQLITE_ENABLE_PREUPDATE_HOOK -DSQLITE_ENABLE_STAT4 \
            -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_UUID -DSQLITE_ENABLE_COLUMN_METADATA \
            -DSQLITE_SECURE_DELETE -DSQLITE_ENABLE_MEMORY_MANAGEMENT -DSQLITE_ENABLE_API_ARMOR \
            -fPIC -shared -mmacosx-version-min=10.15"
    
    LDFLAGS="-shared -install_name @rpath/libsqlite3.dylib"
    
    # Build
    make clean || true
    ./configure --enable-all --disable-static --enable-shared --host=x86_64-apple-darwin
    make -j$(sysctl -n hw.ncpu) sqlite3
    
    # Create output directory
    mkdir -p "$NATIVE_DIR/runtimes/osx-x64/native"
    
    # Copy built library
    cp sqlite3 "$NATIVE_DIR/runtimes/osx-x64/native/libsqlite3.dylib"
    
    log "macOS build completed"
}

# Build for Windows (requires Visual Studio)
build_windows() {
    log "Building SQLite for Windows x64..."
    
    cd "$SQLITE_SRC_DIR"
    
    # Check for Visual Studio
    if ! command -v cl.exe >/dev/null 2>&1; then
        warn "Visual Studio compiler not found. Skipping Windows build."
        return
    fi
    
    # Use nmake to build
    nmake -f Makefile.msc clean
    nmake -f Makefile.msc sqlite3.dll "OPT=-O2 -DNDEBUG -DSQLITE_ENABLE_FTS3 -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 \
        -DSQLITE_ENABLE_JSON1 -DSQLITE_ENABLE_RTREE -DSQLITE_ENABLE_GEOPOLY \
        -DSQLITE_ENABLE_SESSION -DSQLITE_ENABLE_PREUPDATE_HOOK -DSQLITE_ENABLE_STAT4 \
        -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_UUID -DSQLITE_ENABLE_COLUMN_METADATA \
        -DSQLITE_SECURE_DELETE -DSQLITE_ENABLE_MEMORY_MANAGEMENT -DSQLITE_ENABLE_API_ARMOR"
    
    # Create output directory
    mkdir -p "$NATIVE_DIR/runtimes/win-x64/native"
    
    # Copy built library
    cp sqlite3.dll "$NATIVE_DIR/runtimes/win-x64/native/"
    cp sqlite3.lib "$NATIVE_DIR/runtimes/win-x64/native/" 2>/dev/null || true
    
    log "Windows build completed"
}

# Build for ARM64 platforms
build_arm64() {
    log "Building SQLite for ARM64 platforms..."
    
    cd "$SQLITE_SRC_DIR"
    
    # ARM64 Linux
    if [[ "$1" == "linux" ]]; then
        mkdir -p "$NATIVE_DIR/runtimes/linux-arm64/native"
        
        # Cross-compile for ARM64 (requires cross-compilation toolchain)
        if command -v aarch64-linux-gnu-gcc >/dev/null 2>&1; then
            CC=aarch64-linux-gnu-gcc \
            CFLAGS="-O3 -DNDEBUG -DSQLITE_ENABLE_FTS3 -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 \
                    -DSQLITE_ENABLE_JSON1 -DSQLITE_ENABLE_RTREE -DSQLITE_ENABLE_GEOPOLY \
                    -DSQLITE_ENABLE_SESSION -DSQLITE_ENABLE_PREUPDATE_HOOK -DSQLITE_ENABLE_STAT4 \
                    -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_UUID -DSQLITE_ENABLE_COLUMN_METADATA \
                    -DSQLITE_SECURE_DELETE -DSQLITE_ENABLE_MEMORY_MANAGEMENT -DSQLITE_ENABLE_API_ARMOR \
                    -fPIC" \
            ./configure --host=aarch64-linux-gnu --enable-all --disable-static --enable-shared
            make -j$(nproc) sqlite3
            cp sqlite3 "$NATIVE_DIR/runtimes/linux-arm64/native/"
            ln -sf sqlite3 "$NATIVE_DIR/runtimes/linux-arm64/native/libsqlite3.so"
            log "ARM64 Linux build completed"
        else
            warn "ARM64 cross-compilation toolchain not found. Skipping ARM64 Linux build."
        fi
    fi
    
    # ARM64 macOS
    if [[ "$1" == "macos" && "$(uname -m)" == "arm64" ]]; then
        mkdir -p "$NATIVE_DIR/runtimes/osx-arm64/native"
        
        CFLAGS="-O3 -DNDEBUG -DSQLITE_ENABLE_FTS3 -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 \
                -DSQLITE_ENABLE_JSON1 -DSQLITE_ENABLE_RTREE -DSQLITE_ENABLE_GEOPOLY \
                -DSQLITE_ENABLE_SESSION -DSQLITE_ENABLE_PREUPDATE_HOOK -DSQLITE_ENABLE_STAT4 \
                -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_UUID -DSQLITE_ENABLE_COLUMN_METADATA \
                -DSQLITE_SECURE_DELETE -DSQLITE_ENABLE_MEMORY_MANAGEMENT -DSQLITE_ENABLE_API_ARMOR \
                -fPIC -shared -mmacosx-version-min=11.0"
        
        ./configure --enable-all --disable-static --enable-shared --host=arm64-apple-darwin
        make -j$(sysctl -n hw.ncpu) sqlite3
        cp sqlite3 "$NATIVE_DIR/runtimes/osx-arm64/native/libsqlite3.dylib"
        log "ARM64 macOS build completed"
    fi
}

# Validate builds
validate_builds() {
    log "Validating built libraries..."
    
    local failed_builds=0
    
    for platform_dir in "$NATIVE_DIR"/runtimes/*/native; do
        if [[ -d "$platform_dir" ]]; then
            local platform_name=$(basename "$(dirname "$platform_dir")")
            local lib_count=$(find "$platform_dir" -name "*.so" -o -name "*.dll" -o -name "*.dylib" | wc -l)
            
            if [[ $lib_count -gt 0 ]]; then
                log "✓ $platform_name: $lib_count library files found"
                
                # Check if libraries are properly built
                for lib_file in "$platform_dir"/*.{so,dll,dylib}; do
                    if [[ -f "$lib_file" ]]; then
                        local file_size=$(stat -c%s "$lib_file" 2>/dev/null || stat -f%z "$lib_file" 2>/dev/null || echo "0")
                        if [[ $file_size -gt 100000 ]]; then  # At least 100KB
                            log "  ✓ $(basename "$lib_file"): $file_size bytes"
                        else
                            warn "  ⚠ $(basename "$lib_file"): Size too small ($file_size bytes)"
                            failed_builds=$((failed_builds + 1))
                        fi
                    fi
                done
            else
                warn "⚠ $platform_name: No library files found"
                failed_builds=$((failed_builds + 1))
            fi
        fi
    done
    
    if [[ $failed_builds -gt 0 ]]; then
        warn "$failed_builds builds failed validation"
    else
        log "All builds passed validation"
    fi
}

# Create build info
create_build_info() {
    log "Creating build information..."
    
    local build_info="$NATIVE_DIR/build-info.json"
    local build_date=$(date -u +"%Y-%m-%dT%H:%M:%SZ")
    local git_commit=$(git -C "$PROJECT_ROOT" rev-parse HEAD 2>/dev/null || echo "unknown")
    local sqlite_version=$(cat "$SQLITE_SRC_DIR/VERSION" 2>/dev/null || echo "unknown")
    
    cat > "$build_info" << EOF
{
  "build_date": "$build_date",
  "git_commit": "$git_commit",
  "sqlite_version": "$sqlite_version",
  "platforms": [
EOF
    
    local first=true
    for platform_dir in "$NATIVE_DIR"/runtimes/*/native; do
        if [[ -d "$platform_dir" ]]; then
            local platform_name=$(basename "$(dirname "$platform_dir")")
            if [[ "$first" == "true" ]]; then
                first=false
            else
                echo "," >> "$build_info"
            fi
            echo -n "    \"$platform_name\"" >> "$build_info"
        fi
    done
    
    cat >> "$build_info" << EOF

  ],
  "features": [
    "FTS3",
    "FTS4", 
    "FTS5",
    "JSON1",
    "RTREE",
    "GEOPOLY",
    "SESSION",
    "STAT4",
    "MATH_FUNCTIONS",
    "UUID",
    "COLUMN_METADATA",
    "SECURE_DELETE",
    "MEMORY_MANAGEMENT",
    "API_ARMOR"
  ]
}
EOF
    
    log "Build information saved to $build_info"
}

# Main execution
main() {
    log "Starting SharpQLite native library build process..."
    
    # Parse command line arguments
    local platforms=()
    local skip_validation=false
    
    while [[ $# -gt 0 ]]; do
        case $1 in
            --platforms)
                IFS=',' read -ra platforms <<< "$2"
                shift 2
                ;;
            --skip-validation)
                skip_validation=true
                shift
                ;;
            --help|-h)
                echo "Usage: $0 [--platforms linux,macos,windows] [--skip-validation]"
                echo "Builds SQLite native libraries for SharpQLite"
                echo ""
                echo "Options:"
                echo "  --platforms      Comma-separated list of platforms to build"
                echo "  --skip-validation Skip build validation"
                echo "  --help           Show this help message"
                exit 0
                ;;
            *)
                error "Unknown option: $1"
                ;;
        esac
    done
    
    # Default to building for current platform
    if [[ ${#platforms[@]} -eq 0 ]]; then
        case "$(uname -s)" in
            Linux*) platforms=("linux") ;;
            Darwin*) platforms=("macos") ;;
            CYGWIN*|MINGW*|MSYS*) platforms=("windows") ;;
            *) error "Unsupported platform" ;;
        esac
    fi
    
    # Execute build steps
    check_dependencies
    prepare_build
    
    for platform in "${platforms[@]}"; do
        case "$platform" in
            linux)
                build_linux
                build_arm64 linux
                ;;
            macos)
                build_macos
                build_arm64 macos
                ;;
            windows)
                build_windows
                ;;
            *)
                warn "Unknown platform: $platform"
                ;;
        esac
    done
    
    if [[ "$skip_validation" == "false" ]]; then
        validate_builds
    fi
    
    create_build_info
    
    log "Native library build process completed successfully!"
    log "Native libraries are available in: $NATIVE_DIR"
}

# Run main function with all arguments
main "$@"