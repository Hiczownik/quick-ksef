import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  OnInit,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged } from 'rxjs';
import { toProblemDetails } from '../../../core/api/problem-details';
import { confirm } from '../../../shared/confirm-dialog/confirm-dialog';
import { Contractor, ContractorsService, Page } from '../contractors.service';

/** Wait this long after the last keystroke before searching, instead of sending a request per letter. */
const SEARCH_DEBOUNCE_MS = 300;
export const PAGE_SIZE = 20;

@Component({
  selector: 'app-contractor-list',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatTableModule,
    MatTooltipModule,
  ],
  templateUrl: './contractor-list.html',
  styleUrl: './contractor-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ContractorList implements OnInit {
  private readonly contractors = inject(ContractorsService);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly columns = ['name', 'nip', 'address', 'actions'] as const;
  protected readonly pageSize = PAGE_SIZE;
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly page = signal<Page<Contractor> | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  /** 0-based, like MatPaginator; the API counts pages from 1. */
  private pageIndex = 0;
  /** Stops a slow earlier response from overwriting a newer one, e.g. while typing in the search box. */
  private latestRequest = 0;

  ngOnInit(): void {
    this.search.valueChanges
      .pipe(
        debounceTime(SEARCH_DEBOUNCE_MS),
        distinctUntilChanged(),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(() => {
        this.pageIndex = 0;
        void this.load();
      });

    void this.load();
  }

  protected changePage(event: PageEvent): void {
    this.pageIndex = event.pageIndex;
    void this.load();
  }

  protected async delete(contractor: Contractor): Promise<void> {
    const confirmed = await confirm(this.dialog, {
      title: 'Delete contractor?',
      message: `${contractor.name} will be removed from your list. Invoices already issued to them keep their data.`,
      confirmLabel: 'Delete',
    });
    if (!confirmed) {
      return;
    }

    try {
      await this.contractors.delete(contractor.id);
      this.snackBar.open(`${contractor.name} deleted.`);
      await this.load();
    } catch (error) {
      this.error.set(toProblemDetails(error).title);
    }
  }

  private async load(): Promise<void> {
    const request = ++this.latestRequest;
    this.loading.set(true);
    this.error.set(null);
    try {
      const page = await this.contractors.list({
        search: this.search.value.trim(),
        page: this.pageIndex + 1,
        pageSize: PAGE_SIZE,
      });
      if (request === this.latestRequest) {
        this.page.set(page);
      }
    } catch (error) {
      if (request === this.latestRequest) {
        this.error.set(toProblemDetails(error).title);
      }
    } finally {
      if (request === this.latestRequest) {
        this.loading.set(false);
      }
    }
  }
}
