import { CommonModule } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="auth-card card">
      <h1>Welcome back to Hawli</h1>
      <p class="subtitle">Sign in to manage campaigns, follow verified charities, and track donations.</p>

      @if (error()) {
        <div class="alert alert-error">{{ error() }}</div>
      }

      <form (ngSubmit)="submit()" #form="ngForm">
        <label class="field">
          <span>Email</span>
          <input type="email" name="email" [(ngModel)]="email" required placeholder="you@example.com" />
        </label>

        <label class="field">
          <span>Password</span>
          <input type="password" name="password" [(ngModel)]="password" required placeholder="••••••••" />
        </label>

        <button class="btn btn-primary full-width" type="submit" [disabled]="loading() || form.invalid">
          {{ loading() ? 'Signing in...' : 'Sign In' }}
        </button>
      </form>

      <p class="auth-footer">
        New to Hawli? <a routerLink="/auth/register">Create an account</a>
      </p>
    </div>
  `,
  styles: [`
    .auth-card { max-width: 440px; margin: 2.5rem auto; }
    .subtitle { color: var(--muted); margin-bottom: 1.25rem; font-size: 0.95rem; }
    .auth-footer { margin-top: 1.25rem; text-align: center; font-size: 0.9rem; color: var(--muted); }
    .full-width { width: 100%; margin-top: 0.5rem; }
  `]
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  email = '';
  password = '';
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  submit(): void {
    this.loading.set(true);
    this.error.set(null);

    this.auth.login({ email: this.email, password: this.password }).subscribe({
      next: () => {
        const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl') || '/explore';
        this.router.navigateByUrl(returnUrl);
      },
      error: (err) => {
        this.error.set(err?.error?.error || 'Invalid credentials or suspended account.');
        this.loading.set(false);
      }
    });
  }
}
