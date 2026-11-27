import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  OnInit,
  signal,
} from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { toProblemDetails } from '../../core/api/problem-details';
import { AuthService } from '../../core/auth/auth.service';
import { formatAmount } from '../../shared/money/decimal';
import { PaymentFilter } from '../invoices/invoices.service';
import { Dashboard as DashboardData, DashboardService } from './dashboard.service';
import { RevenueChart } from './revenue-chart';

const plural = (count: number, one: string, many: string): string =>
  `${count} ${count === 1 ? one : many}`;

/**
 * The start page: this month's sales, money still to come in, what's overdue and what isn't in KSeF yet,
 * with links into the invoice list filtered to exactly those invoices. A new user gets the first steps instead.
 */
@Component({
  selector: 'app-dashboard',
  imports: [MatCardModule, MatIconModule, MatProgressBarModule, RouterLink, RevenueChart],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Dashboard implements OnInit {
  private readonly dashboards = inject(DashboardService);

  protected readonly user = inject(AuthService).currentUser;
  protected readonly data = signal<DashboardData | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  protected readonly formatAmount = formatAmount;
  protected readonly plural = plural;
  protected readonly PaymentFilter = PaymentFilter;

  protected readonly thisMonth = computed(() => this.data()?.months.at(-1) ?? null);

  /** Nothing issued in the last year, nothing open, no drafts: show how to start instead of zeros. */
  protected readonly isNew = computed(() => {
    const data = this.data();
    return (
      data !== null &&
      data.drafts === 0 &&
      data.unpaid.count === 0 &&
      data.notInKsef === 0 &&
      data.months.every((month) => month.invoiceCount === 0)
    );
  });

  async ngOnInit(): Promise<void> {
    try {
      this.data.set(await this.dashboards.get());
    } catch (error) {
      this.error.set(toProblemDetails(error).title);
    } finally {
      this.loading.set(false);
    }
  }
}
