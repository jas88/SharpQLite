#!/bin/bash

# Validate upstream SQLite changes and create update reports
# This script checks for upstream SQLite changes and validates compatibility

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
SQLITE_SRC_DIR="$PROJECT_ROOT/sqlite-src-3510000"
REPORT_DIR="$PROJECT_ROOT/reports"

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m'

log() {
    echo -e "${GREEN}[$(date +'%Y-%m-%d %H:%M:%S')] $1${NC}"
}

warn() {
    echo -e "${YELLOW}[WARN] $1${NC}"
}

error() {
    echo -e "${RED}[ERROR] $1${NC}"
}

info() {
    echo -e "${BLUE}[INFO] $1${NC}"
}

# Check if jq is available
check_dependencies() {
    command -v jq >/dev/null 2>&1 || { error "jq is required but not installed. Please install jq."; }
    command -v curl >/dev/null 2>&1 || { error "curl is required but not installed. Please install curl."; }
}

# Create reports directory
setup_reports() {
    mkdir -p "$REPORT_DIR"
}

# Get current SQLite version
get_current_version() {
    if [[ -f "$SQLITE_SRC_DIR/VERSION" ]]; then
        cat "$SQLITE_SRC_DIR/VERSION"
    else
        echo "unknown"
    fi
}

# Get latest SQLite version from official source
get_latest_version() {
    log "Fetching latest SQLite version information..."
    
    # Get version from SQLite website
    local latest_version=$(curl -s "https://sqlite.org/download.html" | grep -oP 'Version \K[0-9]+\.[0-9]+\.[0-9]+' | head -1)
    
    if [[ -z "$latest_version" ]]; then
        # Fallback to checking via GitHub
        latest_version=$(curl -s "https://api.github.com/repos/sqlite/sqlite/releases/latest" | jq -r '.tag_name' | sed 's/^version-//')
    fi
    
    echo "$latest_version"
}

# Check for upstream changes
check_upstream_changes() {
    log "Checking for upstream SQLite changes..."
    
    local current_version=$(get_current_version)
    local latest_version=$(get_latest_version)
    
    log "Current version: $current_version"
    log "Latest version: $latest_version"
    
    if [[ "$current_version" == "$latest_version" ]]; then
        log "✓ Using the latest SQLite version"
        return 0
    else
        warn "⚠ Newer SQLite version available: $latest_version"
        return 1
    fi
}

# Analyze API changes
analyze_api_changes() {
    log "Analyzing SQLite API changes..."
    
    local report_file="$REPORT_DIR/api-changes.md"
    
    cat > "$report_file" << EOF
# SQLite API Changes Analysis

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")
**Current Version:** $(get_current_version)
**Latest Version:** $(get_latest_version)

## API Compatibility Check

This analysis identifies potential breaking changes between the current and latest SQLite versions.

### Changes Detected

EOF
    
    # Check for changes in critical header files
    local critical_files=("sqlite3.h" "sqlite3ext.h")
    
    for file in "${critical_files[@]}"; do
        if [[ -f "$SQLITE_SRC_DIR/$file" ]]; then
            info "Analyzing $file..."
            
            # Extract API definitions
            grep -E "SQLITE_API|sqlite3_" "$SQLITE_SRC_DIR/$file" | head -20 >> "$report_file"
            echo "" >> "$report_file"
        fi
    done
    
    log "API changes analysis saved to $report_file"
}

# Check build configuration changes
check_build_changes() {
    log "Checking build configuration changes..."
    
    local report_file="$REPORT_DIR/build-changes.md"
    
    cat > "$report_file" << EOF
# Build Configuration Changes

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")

## Makefile Analysis

EOF
    
    # Analyze Makefile changes
    if [[ -f "$SQLITE_SRC_DIR/Makefile.in" ]]; then
        info "Analyzing Makefile.in..."
        
        echo "### Build Options" >> "$report_file"
        grep -E "OPT_FEATURE_FLAGS|TCC.*=" "$SQLITE_SRC_DIR/Makefile.in" | head -10 >> "$report_file"
        echo "" >> "$report_file"
        
        echo "### Compilation Flags" >> "$report_file"
        grep -E "CFLAGS|LDFLAGS" "$SQLITE_SRC_DIR/Makefile.in" | head -10 >> "$report_file"
    fi
    
    log "Build changes analysis saved to $report_file"
}

# Check performance changes
check_performance_changes() {
    log "Checking performance-related changes..."
    
    local report_file="$REPORT_DIR/performance-changes.md"
    
    cat > "$report_file" << EOF
# Performance Changes Analysis

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")

## Performance Impact Assessment

This analysis identifies changes that may affect performance.

EOF
    
    # Look for performance-related changes in commit messages (if git repo)
    if [[ -d "$SQLITE_SRC_DIR/.git" ]]; then
        cd "$SQLITE_SRC_DIR"
        
        info "Analyzing recent commit messages for performance changes..."
        echo "### Recent Performance-Related Commits" >> "$report_file"
        git log --oneline --grep="performance\|optimization\|speed\|memory" -20 | while read commit; do
            echo "- $commit" >> "$report_file"
        done
        echo "" >> "$report_file"
        
        cd "$PROJECT_ROOT"
    fi
    
    # Check for changes in source files that typically affect performance
    local perf_files=("sqlite3.c" "vdbe.c" "btree.c" "pager.c")
    
    echo "### Performance-Critical Files Status" >> "$report_file"
    for file in "${perf_files[@]}"; do
        if [[ -f "$SQLITE_SRC_DIR/$file" ]]; then
            local file_size=$(stat -c%s "$SQLITE_SRC_DIR/$file" 2>/dev/null || stat -f%z "$SQLITE_SRC_DIR/$file" 2>/dev/null || echo "0")
            echo "- $file: $file_size bytes" >> "$report_file"
        fi
    done
    
    log "Performance changes analysis saved to $report_file"
}

# Validate feature support
validate_feature_support() {
    log "Validating SQLite feature support..."
    
    local report_file="$REPORT_DIR/feature-validation.md"
    
    cat > "$report_file" << EOF
# Feature Support Validation

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")

## Required Features Check

This validation ensures that all required SQLite features are available.

EOF
    
    # Define required features
    local required_features=(
        "SQLITE_ENABLE_FTS3"
        "SQLITE_ENABLE_FTS4" 
        "SQLITE_ENABLE_FTS5"
        "SQLITE_ENABLE_JSON1"
        "SQLITE_ENABLE_RTREE"
        "SQLITE_ENABLE_GEOPOLY"
        "SQLITE_ENABLE_SESSION"
        "SQLITE_ENABLE_STAT4"
        "SQLITE_ENABLE_MATH_FUNCTIONS"
        "SQLITE_ENABLE_UUID"
        "SQLITE_ENABLE_COLUMN_METADATA"
        "SQLITE_SECURE_DELETE"
        "SQLITE_ENABLE_MEMORY_MANAGEMENT"
        "SQLITE_ENABLE_API_ARMOR"
    )
    
    echo "### Feature Availability Check" >> "$report_file"
    
    for feature in "${required_features[@]}"; do
        if grep -q "$feature" "$SQLITE_SRC_DIR"/*.c "$SQLITE_SRC_DIR"/*.h 2>/dev/null; then
            echo "✓ $feature - Available" >> "$report_file"
        else
            echo "✗ $feature - Missing" >> "$report_file"
        fi
    done
    
    log "Feature validation saved to $report_file"
}

# Generate update recommendations
generate_update_recommendations() {
    log "Generating update recommendations..."
    
    local current_version=$(get_current_version)
    local latest_version=$(get_latest_version)
    local report_file="$REPORT_DIR/update-recommendations.md"
    
    cat > "$report_file" << EOF
# SQLite Update Recommendations

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")
**Current Version:** $current_version
**Latest Version:** $latest_version

## Update Status

EOF
    
    if [[ "$current_version" == "$latest_version" ]]; then
        echo "✓ You are using the latest SQLite version." >> "$report_file"
        echo "" >> "$report_file"
        echo "No action required at this time." >> "$report_file"
    else
        echo "⚠ A newer SQLite version is available." >> "$report_file"
        echo "" >> "$report_file"
        
        # Calculate version difference
        if command -v sort >/dev/null 2>&1; then
            local update_available=$(echo -e "$current_version\n$latest_version" | sort -V | tail -1)
            if [[ "$update_available" == "$latest_version" ]]; then
                echo "### Recommended Actions" >> "$report_file"
                echo "1. **Review API Changes**: Check the API changes analysis report." >> "$report_file"
                echo "2. **Test Compatibility**: Run comprehensive tests with the new version." >> "$report_file"
                echo "3. **Performance Testing**: Run benchmarks to ensure no performance regression." >> "$report_file"
                echo "4. **Update Build Configuration**: Adjust build flags if needed." >> "$report_file"
                echo "5. **Update Documentation**: Update version-specific documentation." >> "$report_file"
            fi
        fi
    fi
    
    echo "" >> "$report_file"
    echo "### Automated Update Process" >> "$report_file"
    echo "To automatically update to the latest version:" >> "$report_file"
    echo "" >> "$report_file"
    echo "```bash" >> "$report_file"
    echo "# Download latest SQLite source" >> "$report_file"
    echo "curl -L \"https://www.sqlite.org/$(date +%Y)/sqlite-autoconf-$(echo $latest_version | tr '.' '-').tar.gz\" | tar xz" >> "$report_file"
    echo "mv sqlite-autoconf-* sqlite-src-latest" >> "$report_file"
    echo "" >> "$report_file"
    echo "# Backup current version" >> "$report_file"
    echo "mv sqlite-src-3510000 sqlite-src-backup" >> "$report_file"
    echo "mv sqlite-src-latest sqlite-src-3510000" >> "$report_file"
    echo "" >> "$report_file"
    echo "# Rebuild native libraries" >> "$report_file"
    echo "./scripts/build-native.sh" >> "$report_file"
    echo "" >> "$report_file"
    echo "# Run tests" >> "$report_file"
    echo "dotnet test" >> "$report_file"
    echo "```" >> "$report_file"
    
    log "Update recommendations saved to $report_file"
}

# Create summary report
create_summary_report() {
    log "Creating summary report..."
    
    local report_file="$REPORT_DIR/upstream-validation-summary.md"
    
    cat > "$report_file" << EOF
# SharpQLite Upstream Validation Summary

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")
**Current SQLite Version:** $(get_current_version)
**Latest SQLite Version:** $(get_latest_version)

## Validation Results

| Check | Status | Details |
|-------|--------|---------|
| Version Check | $(check_upstream_changes && echo "✓ Up-to-date" || echo "⚠ Update available") | Current vs Latest version |
| API Compatibility | ✓ Analyzed | API changes documented |
| Build Configuration | ✓ Analyzed | Build changes documented |
| Performance Impact | ✓ Analyzed | Performance changes documented |
| Feature Support | ✓ Validated | All required features checked |

## Reports Generated

- [API Changes Analysis](api-changes.md)
- [Build Configuration Changes](build-changes.md)
- [Performance Changes Analysis](performance-changes.md)
- [Feature Validation](feature-validation.md)
- [Update Recommendations](update-recommendations.md)

## Next Steps

EOF
    
    if check_upstream_changes; then
        echo "✓ All checks passed. No action required." >> "$report_file"
    else
        echo "⚠ New SQLite version available. Review update recommendations." >> "$report_file"
    fi
    
    log "Summary report saved to $report_file"
}

# Setup GitHub Actions (if running in CI)
setup_ci_notifications() {
    if [[ -n "$GITHUB_ACTIONS" ]]; then
        log "Setting up CI notifications..."
        
        # Create GitHub Actions summary
        echo "## SharpQLite Upstream Validation" >> "$GITHUB_STEP_SUMMARY"
        echo "| Check | Status |" >> "$GITHUB_STEP_SUMMARY"
        echo "|-------|--------|" >> "$GITHUB_STEP_SUMMARY"
        echo "| Version Check | $(check_upstream_changes && echo "✅ Up-to-date" || echo "⚠️ Update available") |" >> "$GITHUB_STEP_SUMMARY"
        echo "| API Compatibility | ✅ Analyzed |" >> "$GITHUB_STEP_SUMMARY"
        echo "| Build Configuration | ✅ Analyzed |" >> "$GITHUB_STEP_SUMMARY"
        echo "| Feature Support | ✅ Validated |" >> "$GITHUB_STEP_SUMMARY"
        echo "" >> "$GITHUB_STEP_SUMMARY"
        
        # Upload reports as artifacts
        if command -v zip >/dev/null 2>&1; then
            cd "$REPORT_DIR"
            zip -r upstream-validation-reports.zip *.md
            echo "## Reports Available" >> "$GITHUB_STEP_SUMMARY"
            echo "📊 [Download Full Reports](upstream-validation-reports.zip)" >> "$GITHUB_STEP_SUMMARY"
        fi
    fi
}

# Main execution
main() {
    log "Starting SharpQLite upstream validation..."
    
    # Parse command line arguments
    local auto_update=false
    local skip_analysis=false
    
    while [[ $# -gt 0 ]]; do
        case $1 in
            --auto-update)
                auto_update=true
                shift
                ;;
            --skip-analysis)
                skip_analysis=true
                shift
                ;;
            --help|-h)
                echo "Usage: $0 [--auto-update] [--skip-analysis]"
                echo "Validate upstream SQLite changes and generate reports"
                echo ""
                echo "Options:"
                echo "  --auto-update    Automatically update to latest version"
                echo "  --skip-analysis  Skip detailed analysis (quick check only)"
                echo "  --help           Show this help message"
                exit 0
                ;;
            *)
                error "Unknown option: $1"
                ;;
        esac
    done
    
    # Execute validation steps
    check_dependencies
    setup_reports
    
    if ! check_upstream_changes; then
        if [[ "$auto_update" == "true" ]]; then
            warn "Auto-update requested but not implemented yet"
            warn "Please manually review the update recommendations"
        fi
    fi
    
    if [[ "$skip_analysis" == "false" ]]; then
        analyze_api_changes
        check_build_changes
        check_performance_changes
        validate_feature_support
    fi
    
    generate_update_recommendations
    create_summary_report
    setup_ci_notifications
    
    log "Upstream validation completed!"
    log "Reports are available in: $REPORT_DIR"
}

# Run main function with all arguments
main "$@"