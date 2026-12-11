import React from 'react';
import i18n from '../i18n';

export interface AppErrorBoundaryProps {
  children: React.ReactNode;
  sectionName?: string;
  onReset?: () => void;
}

interface AppErrorBoundaryState {
  hasError: boolean;
  errorMessage: string;
}

/**
 * Error Boundary reutilizable (compatible con Dark y Parchment) para aislar fallos de renderizado
 * tanto en la raíz de la aplicación como en secciones/modales individuales.
 */
export class AppErrorBoundary extends React.Component<
  AppErrorBoundaryProps,
  AppErrorBoundaryState
> {
  constructor(props: AppErrorBoundaryProps) {
    super(props);
    this.state = { hasError: false, errorMessage: '' };
  }

  static getDerivedStateFromError(error: Error): AppErrorBoundaryState {
    return {
      hasError: true,
      errorMessage: error?.message || '',
    };
  }

  componentDidCatch(error: Error, info: React.ErrorInfo): void {
    console.error(
      `[AppErrorBoundary${this.props.sectionName ? `:${this.props.sectionName}` : ''}]`,
      error,
      info.componentStack
    );
  }

  private handleRetry = (): void => {
    this.setState({ hasError: false, errorMessage: '' });
    this.props.onReset?.();
  };

  private handleReload = (): void => {
    window.location.reload();
  };

  render(): React.ReactNode {
    if (!this.state.hasError) {
      return this.props.children;
    }

    const title = i18n.t('errors.boundaryTitle', 'Algo salió mal en esta sección');
    const description = i18n.t(
      'errors.boundaryDescription',
      'Ocurrió un error inesperado al renderizar la interfaz. Puedes reintentar o recargar la página.'
    );
    const retryLabel = i18n.t('errors.boundaryRetry', 'Reintentar');
    const reloadLabel = i18n.t('errors.boundaryReload', 'Recargar página');

    return (
      <section
        className="error-boundary-card fade-in"
        data-testid="error-boundary-fallback"
        role="alert"
      >
        <div className="error-boundary-icon" aria-hidden="true">
          ⚠️
        </div>
        <h2 className="error-boundary-title">
          {this.props.sectionName ? `${title} (${this.props.sectionName})` : title}
        </h2>
        <p className="error-boundary-description">{description}</p>
        {this.state.errorMessage && (
          <code className="error-boundary-detail">{this.state.errorMessage}</code>
        )}
        <div className="error-boundary-actions">
          <button
            type="button"
            className="btn btn-primary btn-sm"
            onClick={this.handleRetry}
          >
            🔄 {retryLabel}
          </button>
          <button
            type="button"
            className="btn btn-secondary btn-sm"
            onClick={this.handleReload}
          >
            ↻ {reloadLabel}
          </button>
        </div>
      </section>
    );
  }
}
