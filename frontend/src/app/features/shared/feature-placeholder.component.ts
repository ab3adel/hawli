import { Component, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';

@Component({
  selector: 'app-feature-placeholder',
  standalone: true,
  template: `
    <div class="card" style="max-width:640px;margin:2rem auto;">
      <h1>{{ title }}</h1>
      <p class="muted">{{ description }}</p>
    </div>
  `
})
export class FeaturePlaceholderComponent {
  private readonly route = inject(ActivatedRoute);
  readonly title = this.route.snapshot.data['title'] ?? 'Hawli Feature';
  readonly description = this.route.snapshot.data['description'] ?? 'Coming in the next sprint.';
}
