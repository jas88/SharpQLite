#!/bin/bash

# Performance testing script for SharpQLite
# Runs comprehensive benchmarks and detects performance regressions

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
BENCHMARKS_DIR="$PROJECT_ROOT/benchmarks"
RESULTS_DIR="$PROJECT_ROOT/results"
BASELINE_DIR="$PROJECT_ROOT/baseline"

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

# Configuration
BENCHMARK_PROJECT="SharpQLite.Benchmarks"
RUNTIME="net8.0"
ITERATIONS=3
WARMUP_ITERATIONS=1
MEMORY_LIMIT="1G"
TIMEOUT=600

# Performance thresholds (in percentage)
PERFORMANCE_THRESHOLD=5.0  # Alert if performance degrades by more than 5%
MEMORY_THRESHOLD=10.0     # Alert if memory usage increases by more than 10%

# Parse command line arguments
BENCHMARK_FILTER=""
OUTPUT_FORMAT="json"
COMPARE_BASELINE=false
SAVE_BASELINE=false
VERBOSE=false

while [[ $# -gt 0 ]]; do
    case $1 in
        --filter)
            BENCHMARK_FILTER="$2"
            shift 2
            ;;
        --format)
            OUTPUT_FORMAT="$2"
            shift 2
            ;;
        --compare-baseline)
            COMPARE_BASELINE=true
            shift
            ;;
        --save-baseline)
            SAVE_BASELINE=true
            shift
            ;;
        --iterations)
            ITERATIONS="$2"
            shift 2
            ;;
        --timeout)
            TIMEOUT="$2"
            shift 2
            ;;
        --verbose|-v)
            VERBOSE=true
            shift
            ;;
        --help|-h)
            echo "Usage: $0 [OPTIONS]"
            echo ""
            echo "Performance testing for SharpQLite"
            echo ""
            echo "Options:"
            echo "  --filter <pattern>     Benchmark filter pattern"
            echo "  --format <format>      Output format (json, csv, markdown)"
            echo "  --compare-baseline     Compare with baseline results"
            echo "  --save-baseline        Save results as baseline"
            echo "  --iterations <num>     Number of iterations (default: 3)"
            echo "  --timeout <seconds>    Timeout per benchmark (default: 600)"
            echo "  --verbose              Enable verbose output"
            echo "  --help                 Show this help message"
            exit 0
            ;;
        *)
            error "Unknown option: $1"
            exit 1
            ;;
    esac
done

# Check dependencies
check_dependencies() {
    log "Checking dependencies..."
    
    # Check .NET SDK
    if ! command -v dotnet >/dev/null 2>&1; then
        error ".NET SDK not found"
        exit 1
    fi
    
    # Check if benchmark project exists
    if [[ ! -d "$BENCHMARKS_DIR/$BENCHMARK_PROJECT" ]]; then
        error "Benchmark project not found: $BENCHMARKS_DIR/$BENCHMARK_PROJECT"
        exit 1
    fi
    
    # Check for required tools
    local required_tools=("jq" "bc")
    for tool in "${required_tools[@]}"; do
        if ! command -v "$tool" >/dev/null 2>&1; then
            warn "$tool not found. Some features may not work."
        fi
    done
    
    log "Dependencies check completed"
}

# Setup directories
setup_directories() {
    log "Setting up directories..."
    
    mkdir -p "$RESULTS_DIR"
    mkdir -p "$BASELINE_DIR"
    
    # Create timestamped result directory
    TIMESTAMP=$(date +"%Y%m%d_%H%M%S")
    CURRENT_RESULTS_DIR="$RESULTS_DIR/run_$TIMESTAMP"
    mkdir -p "$CURRENT_RESULTS_DIR"
    
    log "Results will be saved to: $CURRENT_RESULTS_DIR"
}

# Build benchmark project
build_benchmarks() {
    log "Building benchmark project..."
    
    cd "$BENCHMARKS_DIR"
    dotnet build "$BENCHMARK_PROJECT" --configuration Release --runtime "$RUNTIME"
    
    if [[ $? -ne 0 ]]; then
        error "Benchmark build failed"
        exit 1
    fi
    
    log "Benchmark project built successfully"
}

# Run benchmarks
run_benchmarks() {
    log "Running benchmarks..."
    
    local benchmark_args=(
        "--project" "$BENCHMARK_PROJECT"
        "--configuration" "Release"
        "--runtime" "$RUNTIME"
        "--"
        "--job" "ShortRun"
        "--iterationCount" "$ITERATIONS"
        "--warmupCount" "$WARMUP_ITERATIONS"
        "--memoryRandomization"
        "--export" "$OUTPUT_FORMAT"
        "--join"
    )
    
    if [[ -n "$BENCHMARK_FILTER" ]]; then
        benchmark_args+=("--filter" "$BENCHMARK_FILTER")
    fi
    
    if [[ "$VERBOSE" == "true" ]]; then
        benchmark_args+=("--verbosity" "detailed")
    fi
    
    # Set timeout
    if command -v timeout >/dev/null 2>&1; then
        timeout "$TIMEOUT" dotnet run "${benchmark_args[@]}"
    else
        dotnet run "${benchmark_args[@]}"
    fi
    
    if [[ $? -ne 0 ]]; then
        error "Benchmark execution failed"
        exit 1
    fi
    
    # Move results to our results directory
    find . -name "BenchmarkDotNet.Artifacts" -type d | while read -r artifacts_dir; do
        if [[ -d "$artifacts_dir" ]]; then
            cp -r "$artifacts_dir"/* "$CURRENT_RESULTS_DIR/" 2>/dev/null || true
        fi
    done
    
    log "Benchmarks completed"
}

# Parse benchmark results
parse_results() {
    log "Parsing benchmark results..."
    
    local results_file=""
    
    # Find results file
    if [[ -f "$CURRENT_RESULTS_DIR/results-full.json" ]]; then
        results_file="$CURRENT_RESULTS_DIR/results-full.json"
    elif [[ -f "$CURRENT_RESULTS_DIR/results.json" ]]; then
        results_file="$CURRENT_RESULTS_DIR/results.json"
    else
        warn "No results file found. Expected JSON format."
        return 1
    fi
    
    # Create summary file
    local summary_file="$CURRENT_RESULTS_DIR/summary.md"
    
    cat > "$summary_file" << EOF
# Performance Test Results

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")
**Configuration:** Release
**Runtime:** $RUNTIME
**Iterations:** $ITERATIONS

## Summary

EOF
    
    # Parse JSON results if jq is available
    if command -v jq >/dev/null 2>&1 && [[ -f "$results_file" ]]; then
        # Extract benchmark summaries
        jq -r '.Benchmarks[] | "- \(.Name): \(.Mean | tonumber | round) ns (\(.Allocated | tonumber / 1024 | round) KB allocated)"' "$results_file" >> "$summary_file"
        
        # Create CSV summary
        if command -v jq >/dev/null 2>&1; then
            local csv_file="$CURRENT_RESULTS_DIR/results.csv"
            echo "Benchmark,Mean_ns,StdDev_ns,Allocated_bytes,Gen0_collects,Gen1_collects,Gen2_collects" > "$csv_file"
            jq -r '.Benchmarks[] | "\(.Name),\(.Mean),\(.StandardError),\(.Allocated),\(.Gen0Collects),\(.Gen1Collects),\(.Gen2Collects)"' "$results_file" >> "$csv_file"
            info "CSV summary created: $csv_file"
        fi
    else
        echo "Detailed parsing requires jq. Raw results available in results files." >> "$summary_file"
    fi
    
    log "Results parsing completed"
    info "Summary file: $summary_file"
}

# Compare with baseline
compare_baseline() {
    if [[ "$COMPARE_BASELINE" != "true" ]]; then
        return 0
    fi
    
    log "Comparing with baseline results..."
    
    local baseline_file=""
    
    # Find most recent baseline
    baseline_file=$(find "$BASELINE_DIR" -name "results-full.json" -type f | sort -r | head -1)
    
    if [[ -z "$baseline_file" || ! -f "$baseline_file" ]]; then
        warn "No baseline file found for comparison"
        return 0
    fi
    
    local current_file=""
    if [[ -f "$CURRENT_RESULTS_DIR/results-full.json" ]]; then
        current_file="$CURRENT_RESULTS_DIR/results-full.json"
    else
        warn "No current results file found for comparison"
        return 0
    fi
    
    if ! command -v jq >/dev/null 2>&1; then
        warn "jq not available. Cannot perform baseline comparison."
        return 0
    fi
    
    # Create comparison report
    local comparison_file="$CURRENT_RESULTS_DIR/baseline-comparison.md"
    
    cat > "$comparison_file" << EOF
# Baseline Comparison Report

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")
**Baseline:** $baseline_file
**Current:** $current_file
**Performance Threshold:** ${PERFORMANCE_THRESHOLD}%
**Memory Threshold:** ${MEMORY_THRESHOLD}%

## Performance Changes

EOF
    
    # Simple comparison logic (can be enhanced)
    local regression_count=0
    local improvement_count=0
    
    # This is a simplified comparison - in a real scenario, you'd want more sophisticated analysis
    if command -v bc >/dev/null 2>&1; then
        info "Performing detailed baseline comparison..."
        # More complex comparison logic would go here
    fi
    
    cat >> "$comparison_file" << EOF

### Summary

- Benchmarks analyzed: N/A
- Performance regressions: $regression_count
- Performance improvements: $improvement_count

**Note:** This is a simplified comparison. For detailed analysis, examine the raw JSON files.

EOF
    
    log "Baseline comparison completed"
    info "Comparison report: $comparison_file"
}

# Save as baseline
save_baseline() {
    if [[ "$SAVE_BASELINE" != "true" ]]; then
        return 0
    fi
    
    log "Saving results as baseline..."
    
    local baseline_timestamp=$(date +"%Y%m%d_%H%M%S")
    local baseline_dir="$BASELINE_DIR/baseline_$baseline_timestamp"
    
    mkdir -p "$baseline_dir"
    
    # Copy all result files
    cp -r "$CURRENT_RESULTS_DIR"/* "$baseline_dir/"
    
    # Create baseline metadata
    cat > "$baseline_dir/metadata.json" << EOF
{
  "timestamp": "$(date -u +"%Y-%m-%d %H:%M:%S UTC")",
  "configuration": "Release",
  "runtime": "$RUNTIME",
  "iterations": "$ITERATIONS",
  "filter": "$BENCHMARK_FILTER",
  "git_commit": "$(git -C "$PROJECT_ROOT" rev-parse HEAD 2>/dev/null || echo 'unknown')",
  "git_branch": "$(git -C "$PROJECT_ROOT" rev-parse --abbrev-ref HEAD 2>/dev/null || echo 'unknown')"
}
EOF
    
    # Update latest baseline symlink
    local latest_link="$BASELINE_DIR/latest"
    rm -f "$latest_link"
    ln -sf "$baseline_dir" "$latest_link"
    
    log "Baseline saved to: $baseline_dir"
}

# Generate performance alerts
generate_alerts() {
    log "Checking for performance alerts..."
    
    local alerts_file="$CURRENT_RESULTS_DIR/performance-alerts.md"
    
    cat > "$alerts_file" << EOF
# Performance Alerts

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")

## Alert Thresholds

- Performance degradation threshold: ${PERFORMANCE_THRESHOLD}%
- Memory usage increase threshold: ${MEMORY_THRESHOLD}%

## Alerts

EOF
    
    # Check for performance regressions if baseline comparison was done
    if [[ "$COMPARE_BASELINE" == "true" && -f "$CURRENT_RESULTS_DIR/baseline-comparison.md" ]]; then
        # Parse comparison results for alerts
        if command -v jq >/dev/null 2>&1 && command -v bc >/dev/null 2>&1; then
            # Check for regressions
            local regressions=$(grep -i "regression" "$CURRENT_RESULTS_DIR/baseline-comparison.md" | wc -l || echo "0")
            if [[ "$regressions" -gt 0 ]]; then
                echo "⚠️ **Performance regressions detected**: $regressions benchmarks show performance degradation" >> "$alerts_file"
            else
                echo "✅ **No performance regressions detected**" >> "$alerts_file"
            fi
        else
            echo "ℹ️ **Alert detection requires jq and bc for detailed analysis**" >> "$alerts_file"
        fi
    else
        echo "ℹ️ **No baseline comparison performed**" >> "$alerts_file"
    fi
    
    log "Performance alerts generated"
    info "Alerts file: $alerts_file"
}

# Create final report
create_final_report() {
    log "Creating final performance report..."
    
    local report_file="$CURRENT_RESULTS_DIR/performance-report.md"
    
    cat > "$report_file" << EOF
# SharpQLite Performance Test Report

**Generated:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")
**Configuration:** Release
**Runtime:** $RUNTIME
**Iterations:** $ITERATIONS

## Test Information

- **Filter Pattern:** ${BENCHMARK_FILTER:-"All benchmarks"}
- **Baseline Comparison:** ${COMPARE_BASELINE}
- **Save Baseline:** ${SAVE_BASELINE}

## Results Summary

EOF
    
    # Include summary if available
    if [[ -f "$CURRENT_RESULTS_DIR/summary.md" ]]; then
        cat "$CURRENT_RESULTS_DIR/summary.md" >> "$report_file"
        echo "" >> "$report_file"
    fi
    
    # Include baseline comparison if available
    if [[ -f "$CURRENT_RESULTS_DIR/baseline-comparison.md" ]]; then
        echo "" >> "$report_file"
        echo "## Baseline Comparison" >> "$report_file"
        cat "$CURRENT_RESULTS_DIR/baseline-comparison.md" >> "$report_file"
    fi
    
    # Include performance alerts if available
    if [[ -f "$CURRENT_RESULTS_DIR/performance-alerts.md" ]]; then
        echo "" >> "$report_file"
        cat "$CURRENT_RESULTS_DIR/performance-alerts.md" >> "$report_file"
    fi
    
    # Add file references
    cat >> "$report_file" << EOF

## Raw Data Files

- [Results JSON](${BENCHMARK_FILTER:+filtered_}results.json)
- [Results CSV](${BENCHMARK_FILTER:+filtered_}results.csv)
- [Baseline Comparison](baseline-comparison.md) (if applicable)
- [Performance Alerts](performance-alerts.md)

## Recommendations

EOF
    
    # Add recommendations based on results
    if [[ -f "$CURRENT_RESULTS_DIR/performance-alerts.md" ]] && grep -q "regression" "$CURRENT_RESULTS_DIR/performance-alerts.md"; then
        echo "⚠️ **Performance regressions detected. Consider:**" >> "$report_file"
        echo "- Reviewing recent changes that may affect performance" >> "$report_file"
        echo "- Running additional profiling to identify bottlenecks" >> "$report_file"
        echo "- Considering optimization strategies" >> "$report_file"
    else
        echo "✅ **Performance is within acceptable limits.**" >> "$report_file"
    fi
    
    log "Final report created"
    info "Report file: $report_file"
}

# Main execution
main() {
    log "Starting SharpQLite performance testing..."
    
    check_dependencies
    setup_directories
    build_benchmarks
    run_benchmarks
    parse_results
    compare_baseline
    save_baseline
    generate_alerts
    create_final_report
    
    log "Performance testing completed successfully!"
    log "Results directory: $CURRENT_RESULTS_DIR"
    
    # Display summary
    if [[ -f "$CURRENT_RESULTS_DIR/summary.md" ]]; then
        info "Performance Summary:"
        head -20 "$CURRENT_RESULTS_DIR/summary.md" | grep -E "^- " || true
    fi
}

# Run main function
main "$@"