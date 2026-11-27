import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { formatAmount, formatQuantity } from '../../../shared/money/decimal';
import { VAT_RATES } from '../invoice-totals';
import { InvoiceLine } from '../invoices.service';

/** The items of an invoice, read-only: on the invoice page, and before/after on a correction. */
@Component({
  selector: 'app-lines-table',
  template: `
    <div class="table-container">
      <table>
        @if (caption(); as text) {
          <caption>
            {{
              text
            }}
          </caption>
        }
        <thead>
          <tr>
            <th class="text">#</th>
            <th class="text">Product or service</th>
            <th>Quantity</th>
            <th class="text">Unit</th>
            <th>Net price</th>
            <th>VAT</th>
            <th>Net value</th>
          </tr>
        </thead>
        <tbody>
          @for (line of lines(); track line.position) {
            <tr>
              <td class="text">{{ line.position }}</td>
              <td class="text">{{ line.name }}</td>
              <td>{{ formatQuantity(line.quantity) }}</td>
              <td class="text">{{ line.unit }}</td>
              <td>{{ formatAmount(line.unitNetPrice) }}</td>
              <td>{{ vatRateLabel(line.vatRate) }}</td>
              <td>{{ formatAmount(line.netAmount) }}</td>
            </tr>
          } @empty {
            <tr>
              <td class="text empty" colspan="7">{{ emptyText() }}</td>
            </tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: `
    .table-container {
      overflow-x: auto;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 12px;
    }

    table {
      width: 100%;
      border-collapse: collapse;
      font-variant-numeric: tabular-nums;
    }

    caption {
      padding: 10px 12px 4px;
      text-align: left;
      font: var(--mat-sys-title-small);
    }

    th,
    td {
      padding: 8px 12px;
      text-align: right;
      white-space: nowrap;
    }

    .text {
      text-align: left;
      white-space: normal;
    }

    .empty {
      color: var(--mat-sys-on-surface-variant);
    }

    thead th {
      font-weight: 500;
      color: var(--mat-sys-on-surface-variant);
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }

    tbody tr + tr td {
      border-top: 1px solid var(--mat-sys-outline-variant);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LinesTable {
  readonly lines = input.required<readonly InvoiceLine[]>();
  readonly caption = input<string | null>(null);
  readonly emptyText = input('No items.');

  protected readonly formatAmount = formatAmount;
  protected readonly formatQuantity = formatQuantity;

  protected vatRateLabel(code: string): string {
    return VAT_RATES.find((rate) => rate.code === code)?.label ?? code;
  }
}
