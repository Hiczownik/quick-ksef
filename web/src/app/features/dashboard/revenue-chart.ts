import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { formatAmount } from '../../shared/money/decimal';
import { MonthlyRevenue } from './dashboard.service';

const PERCENT = 100;
const MONTH_OFFSET = 1;
const JANUARY = 1;
/** Columns near either edge align their tooltip to that edge, so it stays inside the card. */
const EDGE_COLUMNS = 3;

const monthName = (format: 'short' | 'long', isoMonth: string): string => {
  const [year = 0, month = 1] = isoMonth.split('-').map(Number);
  // UTC on both sides, so the user's time zone can't move the day into another month.
  return new Intl.DateTimeFormat('en-US', {
    month: format,
    ...(format === 'long' ? { year: 'numeric' } : {}),
    timeZone: 'UTC',
  }).format(new Date(Date.UTC(year, month - MONTH_OFFSET, 1)));
};

const isJanuary = (isoMonth: string): boolean => Number(isoMonth.split('-')[1]) === JANUARY;

/**
 * Net sales per month as columns. One series, so no legend: the card's title names it.
 * Every column is focusable and shows its numbers on hover and focus; the same numbers are in the table
 * under the chart, so nothing depends on the tooltip or on color.
 */
@Component({
  selector: 'app-revenue-chart',
  template: `
    <div class="plot">
      <div class="scale">
        <span class="scale-value">{{ formatAmount(max()) }} {{ currency() }}</span>
        <span class="scale-value">0</span>
      </div>
      <div class="columns" role="group" aria-label="Net sales per month">
        @for (
          month of months();
          track month.month;
          let first = $first, index = $index, count = $count
        ) {
          <button
            type="button"
            class="column"
            [class.start]="index < EDGE_COLUMNS"
            [class.end]="index >= count - EDGE_COLUMNS"
            [attr.aria-label]="describe(month)"
          >
            <span class="bar-area">
              <span class="bar" [style.height.%]="heightOf(month)"></span>
            </span>
            <span class="month">
              {{ shortName(month.month) }}
              @if (first || isJanuary(month.month)) {
                <span class="year">{{ month.month.slice(0, 4) }}</span>
              }
            </span>
            <span class="tooltip" aria-hidden="true">
              <strong>{{ longName(month.month) }}</strong>
              <span>{{ formatAmount(month.net) }} {{ currency() }} net</span>
              <span>{{ formatAmount(month.gross) }} {{ currency() }} gross</span>
              <span>{{ invoices(month.invoiceCount) }}</span>
            </span>
          </button>
        }
      </div>
    </div>

    <details class="table-view">
      <summary>Show as a table</summary>
      <table>
        <thead>
          <tr>
            <th scope="col">Month</th>
            <th scope="col" class="amount">Net ({{ currency() }})</th>
            <th scope="col" class="amount">Gross ({{ currency() }})</th>
            <th scope="col" class="amount">Invoices</th>
          </tr>
        </thead>
        <tbody>
          @for (month of months(); track month.month) {
            <tr>
              <th scope="row">{{ longName(month.month) }}</th>
              <td class="amount">{{ formatAmount(month.net) }}</td>
              <td class="amount">{{ formatAmount(month.gross) }}</td>
              <td class="amount">{{ month.invoiceCount }}</td>
            </tr>
          }
        </tbody>
      </table>
    </details>
  `,
  styles: `
    :host {
      display: block;
    }

    .plot {
      display: flex;
      gap: 8px;
      height: 220px;
    }

    // The highest month's value at the top, zero at the baseline: enough to read the scale without a grid.
    .scale {
      display: flex;
      flex-direction: column;
      justify-content: space-between;
      padding-bottom: 28px;
      text-align: right;
      font: var(--mat-sys-label-small);
      color: var(--mat-sys-on-surface-variant);
      white-space: nowrap;
    }

    .columns {
      flex: 1;
      display: grid;
      grid-template-columns: repeat(12, minmax(0, 1fr));
      min-width: 0;
    }

    // The whole column is the hit target, not just the bar.
    .column {
      position: relative;
      display: flex;
      flex-direction: column;
      align-items: center;
      padding: 0;
      border: 0;
      background: none;
      font: inherit;
      color: inherit;
      cursor: default;
      min-width: 0;

      &:hover .bar,
      &:focus-visible .bar {
        background: var(--mat-sys-on-primary-container);
      }

      &:hover .tooltip,
      &:focus-visible .tooltip {
        display: flex;
      }

      &:focus-visible {
        outline: 2px solid var(--mat-sys-primary);
        outline-offset: 2px;
        border-radius: 4px;
      }
    }

    .bar-area {
      flex: 1;
      width: 100%;
      display: flex;
      align-items: flex-end;
      justify-content: center;
      // The hairline baseline every bar grows from.
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }

    // Thin (at most 24px), rounded at the data end only, square at the baseline.
    .bar {
      width: min(24px, 70%);
      background: var(--mat-sys-primary);
      border-radius: 4px 4px 0 0;
    }

    .month {
      height: 28px;
      padding-top: 4px;
      display: flex;
      flex-direction: column;
      align-items: center;
      font: var(--mat-sys-label-small);
      color: var(--mat-sys-on-surface-variant);
      line-height: 1.1;
    }

    .year {
      font-size: 10px;
    }

    // Inside the plot, at its top: over the tallest bar rather than out of the card.
    .tooltip {
      display: none;
      position: absolute;
      top: 0;
      left: 50%;
      transform: translateX(-50%);
      z-index: 1;
      flex-direction: column;
      gap: 2px;
      padding: 8px 10px;
      border-radius: 8px;
      background: var(--mat-sys-inverse-surface);
      color: var(--mat-sys-inverse-on-surface);
      font: var(--mat-sys-body-small);
      white-space: nowrap;
      pointer-events: none;
      box-shadow: var(--mat-sys-level2);
    }

    .start .tooltip {
      left: 0;
      transform: none;
    }

    .end .tooltip {
      left: auto;
      right: 0;
      transform: none;
    }

    .table-view {
      margin-top: 12px;
      font: var(--mat-sys-body-small);

      summary {
        cursor: pointer;
        color: var(--mat-sys-primary);
      }

      table {
        margin-top: 8px;
        border-collapse: collapse;
        width: 100%;
      }

      th,
      td {
        padding: 4px 8px;
        border-bottom: 1px solid var(--mat-sys-outline-variant);
        text-align: left;
      }

      .amount {
        text-align: right;
        font-variant-numeric: tabular-nums;
      }
    }

    @media (max-width: 600px) {
      .plot {
        height: 180px;
      }

      .scale {
        display: none;
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RevenueChart {
  readonly months = input.required<readonly MonthlyRevenue[]>();
  readonly currency = input.required<string>();

  protected readonly formatAmount = formatAmount;
  protected readonly isJanuary = isJanuary;
  protected readonly EDGE_COLUMNS = EDGE_COLUMNS;

  /** The highest month; the bars are drawn relative to it. */
  protected readonly max = computed(() =>
    this.months().reduce((highest, month) => Math.max(highest, month.net), 0),
  );

  protected heightOf(month: MonthlyRevenue): number {
    const max = this.max();
    return max > 0 ? (Math.max(month.net, 0) / max) * PERCENT : 0;
  }

  protected shortName(isoMonth: string): string {
    return monthName('short', isoMonth);
  }

  protected longName(isoMonth: string): string {
    return monthName('long', isoMonth);
  }

  protected invoices(count: number): string {
    return count === 1 ? '1 invoice' : `${count} invoices`;
  }

  /** What a screen reader says for a column: the same as the tooltip. */
  protected describe(month: MonthlyRevenue): string {
    const currency = this.currency();
    return `${this.longName(month.month)}: ${formatAmount(month.net)} ${currency} net, ${formatAmount(month.gross)} ${currency} gross, ${this.invoices(month.invoiceCount)}`;
  }
}
