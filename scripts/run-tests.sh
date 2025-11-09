#!/bin/bash

# SharpQLite Test Runner
# Comprehensive test execution script for all test categories

set -e

# Configuration
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(dirname "$SCRIPT_DIR")"
BUILD_CONFIG=${BUILD_CONFIG:-Release}
TEST_OUTPUT_DIR="$ROOT_DIR/test-results"
TIMESTAMP=$(date +"%Y%m%d-%H%M%S")

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m' # No Color

# Logging functions
log_info() {
    echo -e "${BLUE}[INFO]${NC} $1"
}

log_success() {
    echo -e "${GREEN}[SUCCESS]${NC} $1"
}

log_warning() {
    echo -e "${YELLOW}[WARNING]${NC} $1"
}

log_error() {
    echo -e "${RED}[ERROR]${NC} $1"
}

log_step() {
    echo -e "\n${BLUE}=== $1 ===${NC}"
}

# Create output directory
mkdir -p "$TEST_OUTPUT_DIR"

# Function to run tests and capture results
run_test_project() {
    local project_path="$1"
    local project_name=$(basename "$project_path")
    local log_file="$TEST_OUTPUT_DIR/${project_name}-${TIMESTAMP}.log"
    local results_file="$TEST_OUTPUT_DIR/${project_name}-${TIMESTAMP}.xml"

    log_step "Running tests for $project_name"

    if [ ! -d "$project_path" ]; then
        log_error "Project directory not found: $project_path"
        return 1
    fi

    cd "$project_path"

    # Build the project
    log_info "Building $project_name..."
    if dotnet build --configuration "$BUILD_CONFIG" --no-restore > "$log_file.build" 2>&1; then
        log_success "Build completed for $project_name"
    else
        log_error "Build failed for $project_name"
        cat "$log_file.build"
        return 1
    fi

    # Run tests
    log_info "Running tests for $project_name..."
    local test_cmd="dotnet test --configuration \"$BUILD_CONFIG\" --no-build --logger \"trx;LogFileName=${project_name}-${TIMESTAMP}.trx\" --logger \"xunit;LogFilePath=$results_file\" --results-directory \"$TEST_OUTPUT_DIR\""

    if eval "$test_cmd" > "$log_file" 2>&1; then
        log_success "Tests passed for $project_name"
        return 0
    else
        log_error "Tests failed for $project_name"
        log_info "Check log file: $log_file"
        return 1
    fi
}

# Function to run performance benchmarks
run_performance_tests() {
    local benchmark_path="$ROOT_DIR/benchmarks/SharpQLite.Benchmarks"

    if [ ! -d "$benchmark_path" ]; then
        log_warning "Benchmark project not found: $benchmark_path"
        return 0
    fi

    log_step "Running Performance Benchmarks"

    cd "$benchmark_path"

    log_info "Building benchmarks..."
    if dotnet build --configuration "$BUILD_CONFIG" > "$TEST_OUTPUT_DIR/benchmark-build.log" 2>&1; then
        log_success "Benchmarks built successfully"
    else
        log_error "Benchmark build failed"
        return 1
    fi

    log_info "Running benchmarks..."
    if dotnet run --configuration "$BUILD_CONFIG" -- --export "$TEST_OUTPUT_DIR/benchmark-results-${TIMESTAMP}.json" > "$TEST_OUTPUT_DIR/benchmark-${TIMESTAMP}.log" 2>&1; then
        log_success "Benchmarks completed successfully"
        log_info "Results saved to: $TEST_OUTPUT_DIR/benchmark-results-${TIMESTAMP}.json"
    else
        log_error "Benchmarks failed"
        return 1
    fi
}

# Function to run memory leak detection
run_memory_tests() {
    local memory_test_path="$ROOT_DIR/tests/SharpQLite.MemoryTests"

    if [ ! -d "$memory_test_path" ]; then
        log_warning "Memory test project not found: $memory_test_path"
        return 0
    fi

    log_step "Running Memory Leak Detection Tests"

    run_test_project "$memory_test_path"
}

# Function to run integration tests
run_integration_tests() {
    local integration_test_path="$ROOT_DIR/tests/SharpQLite.IntegrationTests"

    if [ ! -d "$integration_test_path" ]; then
        log_warning "Integration test project not found: $integration_test_path"
        return 0
    fi

    log_step "Running Integration Tests"

    run_test_project "$integration_test_path"
}

# Function to run compatibility tests
run_compatibility_tests() {
    local compatibility_test_path="$ROOT_DIR/tests/SharpQLite.CompatibilityTests"

    if [ ! -d "$compatibility_test_path" ]; then
        log_warning "Compatibility test project not found: $compatibility_test_path"
        return 0
    fi

    log_step "Running Compatibility Tests"

    run_test_project "$compatibility_test_path"
}

# Function to generate test report
generate_test_report() {
    log_step "Generating Test Report"

    local report_file="$TEST_OUTPUT_DIR/test-report-${TIMESTAMP}.md"

    cat > "$report_file" << EOF
# SharpQLite Test Report

**Generated:** $(date)
**Build Configuration:** $BUILD_CONFIG
**Test Results Directory:** $TEST_OUTPUT_DIR

## Test Summary

EOF

    # Count test results
    local total_tests=0
    local passed_tests=0
    local failed_projects=0

    for log_file in "$TEST_OUTPUT_DIR"/*.log; do
        if [ -f "$log_file" ]; then
            local project_name=$(basename "$log_file" "-${TIMESTAMP}.log")
            local test_count=$(grep -c "Total tests:" "$log_file" 2>/dev/null || echo "0")
            local passed_count=$(grep -c "Passed:" "$log_file" 2>/dev/null || echo "0")
            local failed_count=$(grep -c "Failed:" "$log_file" 2>/dev/null || echo "0")

            if [ "$test_count" -gt 0 ]; then
                total_tests=$((total_tests + test_count))
                passed_tests=$((passed_tests + passed_count))

                echo "### $project_name" >> "$report_file"
                echo "- Total Tests: $test_count" >> "$report_file"
                echo "- Passed: $passed_count" >> "$report_file"
                echo "- Failed: $failed_count" >> "$report_file"
                echo "- Log: [$(basename "$log_file")]($(basename "$log_file"))" >> "$report_file"
                echo "" >> "$report_file"
            fi
        fi
    done

    local pass_rate=0
    if [ "$total_tests" -gt 0 ]; then
        pass_rate=$((passed_tests * 100 / total_tests))
    fi

    cat >> "$report_file" << EOF
## Overall Results

- **Total Tests:** $total_tests
- **Passed:** $passed_tests
- **Pass Rate:** ${pass_rate}%

## Test Artifacts

- **Test Logs:** \`$TEST_OUTPUT_DIR/*.log\`
- **Test Results:** \`$TEST_OUTPUT_DIR/*.xml\`
- **Benchmark Results:** \`$TEST_OUTPUT_DIR/benchmark-results-*.json\`

## Next Steps

1. Review any failed tests in the detailed logs
2. Check performance benchmarks against baseline
3. Verify compatibility test results
4. Update documentation if needed

EOF

    log_success "Test report generated: $report_file"

    # Display summary
    echo -e "\n${BLUE}=== Test Summary ===${NC}"
    echo "Total Tests: $total_tests"
    echo "Passed: $passed_tests"
    echo "Pass Rate: ${pass_rate}%"

    if [ "$pass_rate" -eq 100 ]; then
        log_success "All tests passed! 🎉"
        return 0
    elif [ "$pass_rate" -ge 90 ]; then
        log_warning "Most tests passed (${pass_rate}%), but some failures need attention"
        return 0
    else
        log_error "Significant test failures detected (${pass_rate}% pass rate)"
        return 1
    fi
}

# Function to cleanup old test results
cleanup_old_results() {
    log_info "Cleaning up old test results (keeping last 5 runs)..."

    cd "$TEST_OUTPUT_DIR"
    ls -t | tail -n +6 | xargs -r rm -rf
}

# Function to show usage
show_usage() {
    echo "Usage: $0 [OPTIONS]"
    echo ""
    echo "Options:"
    echo "  -c, --config CONFIG     Build configuration (Debug|Release) [default: Release]"
    echo "  -u, --unit              Run only unit tests"
    echo "  -i, --integration       Run only integration tests"
    echo "  -m, --memory            Run only memory leak tests"
    echo "  -p, --performance      Run only performance benchmarks"
    echo "  -b, --compatibility    Run only compatibility tests"
    echo "  -a, --all              Run all tests (default)"
    echo "  -r, --report           Generate test report only"
    echo "  --cleanup              Cleanup old test results"
    echo "  -h, --help             Show this help message"
    echo ""
    echo "Examples:"
    echo "  $0                      # Run all tests"
    echo "  $0 -c Debug             # Run all tests with Debug configuration"
    echo "  $0 -u -i                # Run unit and integration tests only"
    echo "  $0 --cleanup           # Cleanup old test results"
}

# Parse command line arguments
RUN_UNIT=true
RUN_INTEGRATION=true
RUN_MEMORY=true
RUN_PERFORMANCE=true
RUN_COMPATIBILITY=true
GENERATE_REPORT_ONLY=false
CLEANUP_ONLY=false

while [[ $# -gt 0 ]]; do
    case $1 in
        -c|--config)
            BUILD_CONFIG="$2"
            shift 2
            ;;
        -u|--unit)
            RUN_UNIT=true
            RUN_INTEGRATION=false
            RUN_MEMORY=false
            RUN_PERFORMANCE=false
            RUN_COMPATIBILITY=false
            shift
            ;;
        -i|--integration)
            RUN_UNIT=false
            RUN_INTEGRATION=true
            RUN_MEMORY=false
            RUN_PERFORMANCE=false
            RUN_COMPATIBILITY=false
            shift
            ;;
        -m|--memory)
            RUN_UNIT=false
            RUN_INTEGRATION=false
            RUN_MEMORY=true
            RUN_PERFORMANCE=false
            RUN_COMPATIBILITY=false
            shift
            ;;
        -p|--performance)
            RUN_UNIT=false
            RUN_INTEGRATION=false
            RUN_MEMORY=false
            RUN_PERFORMANCE=true
            RUN_COMPATIBILITY=false
            shift
            ;;
        -b|--compatibility)
            RUN_UNIT=false
            RUN_INTEGRATION=false
            RUN_MEMORY=false
            RUN_PERFORMANCE=false
            RUN_COMPATIBILITY=true
            shift
            ;;
        -a|--all)
            RUN_UNIT=true
            RUN_INTEGRATION=true
            RUN_MEMORY=true
            RUN_PERFORMANCE=true
            RUN_COMPATIBILITY=true
            shift
            ;;
        -r|--report)
            GENERATE_REPORT_ONLY=true
            shift
            ;;
        --cleanup)
            CLEANUP_ONLY=true
            shift
            ;;
        -h|--help)
            show_usage
            exit 0
            ;;
        *)
            log_error "Unknown option: $1"
            show_usage
            exit 1
            ;;
    esac
done

# Main execution
main() {
    log_info "SharpQLite Test Runner"
    log_info "Root Directory: $ROOT_DIR"
    log_info "Build Configuration: $BUILD_CONFIG"
    log_info "Test Output Directory: $TEST_OUTPUT_DIR"

    if [ "$CLEANUP_ONLY" = true ]; then
        cleanup_old_results
        exit 0
    fi

    if [ "$GENERATE_REPORT_ONLY" = true ]; then
        generate_test_report
        exit 0
    fi

    # Clean up old results
    cleanup_old_results

    local failed_projects=0

    # Restore dependencies
    log_step "Restoring Dependencies"
    cd "$ROOT_DIR"
    if dotnet restore > "$TEST_OUTPUT_DIR/restore.log" 2>&1; then
        log_success "Dependencies restored successfully"
    else
        log_error "Failed to restore dependencies"
        cat "$TEST_OUTPUT_DIR/restore.log"
        exit 1
    fi

    # Run tests based on configuration
    if [ "$RUN_UNIT" = true ]; then
        if ! run_test_project "$ROOT_DIR/tests/SharpQLite.Tests"; then
            failed_projects=$((failed_projects + 1))
        fi
    fi

    if [ "$RUN_INTEGRATION" = true ]; then
        if ! run_integration_tests; then
            failed_projects=$((failed_projects + 1))
        fi
    fi

    if [ "$RUN_MEMORY" = true ]; then
        if ! run_memory_tests; then
            failed_projects=$((failed_projects + 1))
        fi
    fi

    if [ "$RUN_COMPATIBILITY" = true ]; then
        if ! run_compatibility_tests; then
            failed_projects=$((failed_projects + 1))
        fi
    fi

    if [ "$RUN_PERFORMANCE" = true ]; then
        if ! run_performance_tests; then
            failed_projects=$((failed_projects + 1))
        fi
    fi

    # Generate final report
    if ! generate_test_report; then
        failed_projects=$((failed_projects + 1))
    fi

    if [ "$failed_projects" -gt 0 ]; then
        log_error "$failed_projects test project(s) failed"
        exit 1
    else
        log_success "All tests completed successfully!"
        exit 0
    fi
}

# Execute main function
main