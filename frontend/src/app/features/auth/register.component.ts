import { CommonModule } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { UserType } from '../../core/models/auth.models';
import { AuthService } from '../../core/services/auth.service';

@Component({
  selector: 'app-register',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="auth-card card">
      <h1>Create your Hawli account</h1>
      <p class="subtitle">Choose whether you are registering as an Individual or a Charity organization.</p>

      <div class="type-toggle">
        <button
          type="button"
          class="toggle-btn"
          [class.active]="userType === 'Individual'"
          (click)="userType = 'Individual'">
          Individual
        </button>
        <button
          type="button"
          class="toggle-btn"
          [class.active]="userType === 'Charity'"
          (click)="userType = 'Charity'">
          Charity Organization
        </button>
      </div>

      @if (userType === 'Charity') {
        <div class="alert alert-info">
          Charity accounts start in <strong>Pending</strong> status and require verification document approval before publishing campaigns.
        </div>
      }

      @if (error()) {
        <div class="alert alert-error">{{ error() }}</div>
      }

      <form (ngSubmit)="submit()" #form="ngForm">
        <label class="field">
          <span>{{ userType === 'Charity' ? 'Organization Name' : 'Full Name' }}</span>
          <input type="text" name="fullName" [(ngModel)]="fullName" required />
        </label>

        <label class="field">
          <span>Email</span>
          <input type="email" name="email" [(ngModel)]="email" required />
        </label>

        <label class="field">
          <span>Password (min 8 chars)</span>
          <input type="password" name="password" [(ngModel)]="password" required minlength="8" />
        </label>

        @if (userType === 'Individual') {
          <label class="field">
            <span>Study / Educational Background (optional)</span>
            <input type="text" name="studyInfo" [(ngModel)]="studyInfo" placeholder="e.g., B.Sc. Computer Science" />
          </label>
        }

        <label class="field">
          <span>{{ userType === 'Charity' ? 'Mission Statement' : 'Bio' }} (optional)</span>
          <textarea name="bio" [(ngModel)]="bio" rows="3"></textarea>
        </label>

        <button class="btn btn-primary full-width" type="submit" [disabled]="loading() || form.invalid">
          {{ loading() ? 'Creating account...' : 'Create Account' }}
        </button>
      </form>

      <p class="auth-footer">
        Already have an account? <a routerLink="/auth/login">Sign in</a>
      </p>
    </div>
  `,
  styles: [`
    .auth-card { max-width: 500px; margin: 2rem auto; }
    .subtitle { color: var(--muted); margin-bottom: 1rem; font-size: 0.95rem; }
    .type-toggle { display: grid; grid-template-columns: 1fr 1fr; gap: 0.5rem; margin-bottom: 1rem; }
    .toggle-btn {
      padding: 0.65rem; border: 1px solid var(--border); border-radius: 8px;
      background: var(--surface); cursor: pointer; font-weight: 600;
    }
    .toggle-btn.active { background: var(--primary); color: #fff; border-color: var(--primary); }
    .full-width { width: 100%; margin-top: 0.5rem; }
    .auth-footer { margin-top: 1.25rem; text-align: center; font-size: 0.9rem; color: var(--muted); }
  `]
})
export class RegisterComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  userType: UserType = 'Individual';
  fullName = '';
  email = '';
  password = '';
  studyInfo = '';
  bio = '';
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  submit(): void {
    this.loading.set(true);
    this.error.set(null);

    this.auth.register({
      email: this.email,
      password: this.password,
      fullName: this.fullName,
      userType: this.userType,
      studyInfo: this.userType === 'Individual' ? this.studyInfo : undefined,
      bio: this.bio || undefined
    }).subscribe({
      next: () => {
        if (this.userType === 'Charity') {
          this.router.navigate(['/charity-verification']);
        } else {
          this.router.navigate(['/profile']);
        }
      },
      error: (err) => {
        this.error.set(err?.error?.error || 'Could not create account.');
        this.loading.set(false);
      }
    });
  }
}
