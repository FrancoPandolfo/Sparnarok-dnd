import { useState, useEffect, useCallback, useRef, lazy, Suspense } from 'react';
import { useTranslation } from 'react-i18next';
import './App.css';
import type {
  CreatureResponseDto,
  WeaponMasteryResponseDto,
  CreateCreatureRequestDto,
  CreateActionRequestDto,
  WeaponDto,
} from './types/dnd';
import type { PartyResponseDto } from './types/partyEncounter';
import { apiClient, BASE_URL } from './services/apiClient';
import { Navbar } from './components/Navbar';
import { BestiaryView } from './components/BestiaryView';
import { ServerStatusBadge } from './components/ServerStatusBadge';
import { AppErrorBoundary } from './components/AppErrorBoundary';

const MyCharactersView = lazy(() =>
  import('./components/MyCharactersView').then((m) => ({ default: m.MyCharactersView }))
);
const CombatSimulatorView = lazy(() =>
  import('./components/CombatSimulatorView').then((m) => ({ default: m.CombatSimulatorView }))
);
const WeaponIngestionModal = lazy(() =>
  import('./components/WeaponIngestionModal').then((m) => ({ default: m.WeaponIngestionModal }))
);
const LiveSessionModal = lazy(() =>
  import('./components/LiveSessionModal').then((m) => ({ default: m.LiveSessionModal }))
);
const PartyOnboardingModal = lazy(() =>
  import('./components/PartyOnboardingModal').then((m) => ({ default: m.PartyOnboardingModal }))
);
const PartyManagerModal = lazy(() =>
  import('./components/PartyManagerModal').then((m) => ({ default: m.PartyManagerModal }))
);
const PartyStashModal = lazy(() =>
  import('./components/PartyStashModal').then((m) => ({ default: m.PartyStashModal }))
);
import { GoogleOAuthProvider } from '@react-oauth/google';
import { AuthProvider, useAuth } from './context/AuthContext';
import { ToastProvider, useToast } from './context/ToastContext';
import { ConfirmProvider } from './context/ConfirmContext';
import { getLocalizedErrorMessage } from './utils/errorMessages';
import { STORAGE_ERROR_EVENT } from './utils/safeStorage';

const GOOGLE_CLIENT_ID =
  (import.meta as any).env?.VITE_GOOGLE_CLIENT_ID ||
  'mock-google-client-id.apps.googleusercontent.com';



/**
 * Componente principal de la interfaz de usuario de Sparnarok: The Architect's Codex.
 * Orquesta la navegación entre el Bestiario de D&D 5e (2024) y el Simulador Matemático de Combate.
 *
 * @returns {JSX.Element} Vista renderizada del Códice con soporte de internacionalización (i18n).
 */
export function AppContent() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const { showToast } = useToast();
  const lastRejectionRef = useRef<{ message: string; at: number }>({ message: '', at: 0 });

  const [activeTab, setActiveTab] = useState<'bestiary' | 'characters' | 'simulation'>('bestiary');
  const [simulationCount, setSimulationCount] = useState<number>(0);

  const [creatures, setCreatures] = useState<CreatureResponseDto[]>([]);
  const [allMasteries, setAllMasteries] = useState<WeaponMasteryResponseDto[]>([]);
  const [weapons, setWeapons] = useState<WeaponDto[]>([]);
  const [parties, setParties] = useState<PartyResponseDto[]>([]);
  const [isCreateModalOpen, setIsCreateModalOpen] = useState<boolean>(false);
  const [isIngestionModalOpen, setIsIngestionModalOpen] = useState<boolean>(false);
  const [isLiveSessionOpen, setIsLiveSessionOpen] = useState<boolean>(false);
  const [isPartiesModalOpen, setIsPartiesModalOpen] = useState<boolean>(false);
  const [isStashModalOpen, setIsStashModalOpen] = useState<boolean>(false);
  const [liveSessionPartyId, setLiveSessionPartyId] = useState<string | undefined>(undefined);
  const [inviteToken, setInviteToken] = useState<string | null>(null);
  const [isOnboardingModalOpen, setIsOnboardingModalOpen] = useState<boolean>(false);
  const [initialLoadError, setInitialLoadError] = useState<string | null>(null);
  const [reloadCounter, setReloadCounter] = useState<number>(0);

  // Detección reactiva de invitación en la URL (?inviteToken=... o ?joinToken=...)
  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    const token = params.get('inviteToken') || params.get('joinToken');
    if (token) {
      setInviteToken(token);
      setIsOnboardingModalOpen(true);
    }
  }, []);

  // Listeners globales de resiliencia: promesas rechazadas no capturadas y cuota de almacenamiento local
  useEffect(() => {
    const handleUnhandledRejection = (event: PromiseRejectionEvent) => {
      const reason = event.reason;
      if (reason && typeof reason === 'object' && (reason as { name?: string }).name === 'AbortError') {
        return;
      }
      const resolved = getLocalizedErrorMessage(
        reason,
        (key, fallback) => t(key, { defaultValue: fallback }),
        'errors.unexpectedError'
      );
      const now = Date.now();
      if (
        resolved.message === lastRejectionRef.current.message &&
        now - lastRejectionRef.current.at < 3000
      ) {
        return;
      }
      lastRejectionRef.current = { message: resolved.message, at: now };
      showToast({
        type: 'error',
        message: resolved.message,
        correlationId: resolved.correlationId,
      });
    };

    const handleStorageError = () => {
      showToast({
        type: 'warning',
        message: t(
          'errors.storageQuotaExceeded',
          'El almacenamiento local del navegador está lleno. Algunos cambios locales podrían no guardarse.'
        ),
      });
    };

    window.addEventListener('unhandledrejection', handleUnhandledRejection);
    window.addEventListener(STORAGE_ERROR_EVENT, handleStorageError);
    return () => {
      window.removeEventListener('unhandledrejection', handleUnhandledRejection);
      window.removeEventListener(STORAGE_ERROR_EVENT, handleStorageError);
    };
  }, [showToast, t]);

  // Carga inicial de criaturas, catálogo de maestrías, armas y partys (sincronizada con sesión de usuario)
  useEffect(() => {
    const controller = new AbortController();

    const loadData = async () => {
      setInitialLoadError(null);
      const results = await Promise.allSettled([
        apiClient.getCreatures(controller.signal),
        apiClient.getWeaponMasteries(controller.signal),
        apiClient.getWeapons(controller.signal),
        apiClient.getParties(),
      ]);
      if (controller.signal.aborted) return;

      const [creaturesRes, masteriesRes, weaponsRes, partiesRes] = results;
      if (creaturesRes.status === 'fulfilled') setCreatures(creaturesRes.value);
      if (masteriesRes.status === 'fulfilled') setAllMasteries(masteriesRes.value);
      if (weaponsRes.status === 'fulfilled') setWeapons(weaponsRes.value);
      if (partiesRes.status === 'fulfilled') setParties(partiesRes.value);

      const firstRejection = results.find(
        (r): r is PromiseRejectedResult =>
          r.status === 'rejected' &&
          !(r.reason && typeof r.reason === 'object' && (r.reason as { name?: string }).name === 'AbortError')
      );
      if (firstRejection) {
        const resolved = getLocalizedErrorMessage(
          firstRejection.reason,
          (key, fallback) => t(key, { defaultValue: fallback }),
          'errors.loadFailed'
        );
        setInitialLoadError(resolved.message);
      }
    };

    loadData();
    return () => controller.abort();
  }, [user?.id, reloadCounter, t]);

  const [lastQuickRoll, setLastQuickRoll] = useState<string | null>(null);

  /**
   * Incrementa el contador de simulaciones y ejecuta una tirada táctica d20 de demostración rápida.
   */
  const handleIncrementSimulation = useCallback(() => {
    setSimulationCount((prev) => prev + 1);
    const d20 = Math.floor(Math.random() * 20) + 1;
    const badge = d20 === 20 ? `🎯 ¡d20 = 20! ¡Impacto Crítico!` : d20 === 1 ? `💀 ¡d20 = 1! ¡Fallo Crítico!` : `🎲 Tirada d20: ${d20}`;
    setLastQuickRoll(badge);
  }, []);

  /**
   * Incrementa el contador de simulaciones cuando finaliza una ejecución en el Simulador Monte Carlo
   * sin sobrescribir la insignia de tirada rápida d20.
   */
  const handleSimulationCompleted = useCallback(() => {
    setSimulationCount((prev) => prev + 1);
  }, []);

  /**
   * Crea una nueva criatura en el backend y sincroniza el estado local.
   */
  const handleCreateCreature = useCallback(async (data: CreateCreatureRequestDto) => {
    const created = await apiClient.createCreature(data);
    setCreatures((prev) => [created, ...prev.filter((c) => c.id !== created.id)]);
  }, []);

  /**
   * Elimina una criatura del backend y actualiza el estado local.
   */
  const handleDeleteCreature = useCallback(async (id: string) => {
    await apiClient.deleteCreature(id);
    setCreatures((prev) => prev.filter((c) => c.id !== id));
  }, []);

  /**
   * Incorpora una acción táctica a una criatura existente.
   */
  const handleAddAction = useCallback(async (creatureId: string, data: CreateActionRequestDto) => {
    const newAction = await apiClient.addAction(creatureId, data);
    setCreatures((prev) =>
      prev.map((c) => {
        if (c.id === creatureId) {
          return {
            ...c,
            actions: [...c.actions, newAction],
          };
        }
        return c;
      })
    );
  }, []);

  /**
   * Asigna el aprendizaje de una maestría de armas a una criatura.
   */
  const handleLearnMastery = useCallback(async (creatureId: string, masteryId: string) => {
    const updated = await apiClient.learnMastery(creatureId, masteryId);
    setCreatures((prev) =>
      prev.map((c) => (c.id === creatureId ? updated : c))
    );
  }, []);

  return (
    <div className="app-wrapper">
      {/* Barra de Navegación y Acciones Globales */}
      <Navbar
        activeTab={activeTab}
        onTabChange={setActiveTab}
        onOpenCreateModal={() => setIsCreateModalOpen(true)}
        onOpenIngestionModal={() => setIsIngestionModalOpen(true)}
        onOpenLiveSession={() => setIsLiveSessionOpen(true)}
        onOpenPartiesModal={() => setIsPartiesModalOpen(true)}
        onOpenStashModal={() => setIsStashModalOpen(true)}
      />

      {/* Hero Section */}
      <section className="hero-section">
        <h1 className="hero-title">{t('app.title')}</h1>
        <p className="hero-subtitle">{t('app.subtitle')}</p>
      </section>

      {/* Widget Interactivo de Simulación Rápida */}
      <div className="quick-sim-bar">
        <button
          type="button"
          className="counter-button"
          id="simulation-counter-btn"
          onClick={handleIncrementSimulation}
          aria-label={t('app.counterButton', { count: simulationCount })}
          title="Contador de tiradas rápidas de prueba (Fase 1). Para simulaciones masivas con Monte Carlo, accede a la pestaña Simulador."
        >
          🎲 {t('app.counterButton', { count: simulationCount })}
        </button>
        {lastQuickRoll && (
          <span className="quick-roll-badge fade-in" style={{ marginLeft: '12px', fontSize: '0.9rem', color: 'var(--dnd-gold)' }}>
            {lastQuickRoll}
          </span>
        )}
      </div>

      {/* Vista Activa: Bestiario o Simulador */}
      <main>
        {initialLoadError && (
          <div
            className="form-error-banner"
            role="alert"
            data-testid="initial-load-error"
            style={{
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'space-between',
              gap: '0.75rem',
              marginBottom: '1rem',
              flexWrap: 'wrap',
            }}
          >
            <span>⚠️ {initialLoadError}</span>
            <button
              type="button"
              id="initial-load-retry-btn"
              className="btn btn-secondary btn-xs"
              onClick={() => setReloadCounter((c) => c + 1)}
            >
              🔄 {t('common.retry', 'Reintentar')}
            </button>
          </div>
        )}
        {activeTab === 'bestiary' ? (
          <AppErrorBoundary sectionName={t('app.nav.bestiary')}>
            <BestiaryView
              creatures={creatures}
              allMasteries={allMasteries}
              isCreateModalOpen={isCreateModalOpen}
              onCloseCreateModal={() => setIsCreateModalOpen(false)}
              onCreateCreature={handleCreateCreature}
              onDeleteCreature={handleDeleteCreature}
              onAddAction={handleAddAction}
              onLearnMastery={handleLearnMastery}
              onCreatureUpdated={(updated) =>
                setCreatures((prev) => prev.map((c) => (c.id === updated.id ? updated : c)))
              }
              onCreaturesImported={(createdBatch) =>
                setCreatures((prev) => {
                  const importedIds = new Set(createdBatch.map((c) => c.id));
                  return [...createdBatch, ...prev.filter((c) => !importedIds.has(c.id))];
                })
              }
            />
          </AppErrorBoundary>
        ) : activeTab === 'characters' ? (
          <AppErrorBoundary sectionName={t('app.nav.characters', 'Mis Personajes')}>
            <Suspense fallback={<div className="loading-spinner" role="status">{t('common.loading', 'Cargando...')}</div>}>
              <MyCharactersView
                creatures={creatures}
                parties={parties}
                currentUserId={user?.id}
                onHeroSaved={(hero) =>
                  setCreatures((prev) => [hero, ...prev.filter((c) => c.id !== hero.id)])
                }
                onDeleteHero={handleDeleteCreature}
                onPartyUpdated={(updatedParty) =>
                  setParties((prev) => prev.map((p) => (p.id === updatedParty.id ? updatedParty : p)))
                }
              />
            </Suspense>
          </AppErrorBoundary>
        ) : (
          <div className="simulation-tab-container fade-in">
            {/* Vista del Simulador Táctico de Montecarlo */}
            <AppErrorBoundary sectionName={t('app.nav.simulation')}>
              <Suspense fallback={<div className="loading-spinner" role="status">{t('common.loading', 'Cargando...')}</div>}>
                <CombatSimulatorView
                  creatures={creatures}
                  weapons={weapons}
                  onRunSimulation={apiClient.runMontecarlo}
                  onSimulationCompleted={handleSimulationCompleted}
                  onHeroCreated={(hero) => setCreatures((prev) => [hero, ...prev.filter((c) => c.id !== hero.id)])}
                />
              </Suspense>
            </AppErrorBoundary>

            {/* Grid de capacidades del motor de simulación */}
            <section className="features-grid">
              <article className="feature-box">
                <h2 className="feature-title">Combat Math Matrix</h2>
                <p className="feature-desc">{t('app.features.combatMath')}</p>
              </article>
              <article className="feature-box">
                <h2 className="feature-title">World Orchestration</h2>
                <p className="feature-desc">{t('app.features.worldOrchestration')}</p>
              </article>
              <article className="feature-box">
                <h2 className="feature-title">Architectural Rigor</h2>
                <p className="feature-desc">{t('app.features.architecture')}</p>
              </article>
            </section>

            {/* Enlaces de documentación técnica */}
            <footer className="doc-section">
              <span className="feature-title">{t('app.documentation.title')}</span>
              <nav className="doc-links">
                <a
                  href={`${BASE_URL}/swagger`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="doc-link"
                >
                  {t('app.documentation.swaggerLink')} &rarr;
                </a>
                <a
                  href="https://github.com/FrancoPandolfo/Sparnarok-dnd/tree/main/docs/adrs"
                  target="_blank"
                  rel="noopener noreferrer"
                  className="doc-link"
                >
                  {t('app.documentation.adrsLink')} &rarr;
                </a>
              </nav>
            </footer>
          </div>
        )}
      </main>

      {/* Modal de Ingesta Masiva de Armas (CSV) */}
      {isIngestionModalOpen && (
        <AppErrorBoundary
          sectionName={t('app.sections.weaponIngestion', 'Importar Armas (CSV)')}
          onReset={() => setIsIngestionModalOpen(false)}
        >
          <Suspense fallback={null}>
            <WeaponIngestionModal
              isOpen={isIngestionModalOpen}
              onClose={() => setIsIngestionModalOpen(false)}
              onUpload={async (file) => {
                const res = await apiClient.uploadWeaponsCsv(file);
                try {
                  const refreshedWeapons = await apiClient.getWeapons();
                  setWeapons(refreshedWeapons);
                } catch {
                  // No bloquear el resultado de la ingesta si falla el refresco
                }
                return res;
              }}
            />
          </Suspense>
        </AppErrorBoundary>
      )}

      {/* Modal de Modo Partida Colaborativo (Tracker de Iniciativa & Mis Notas Privadas) */}
      {isLiveSessionOpen && (
        <AppErrorBoundary
          sectionName={t('app.sections.liveSession', 'Modo Partida en Vivo')}
          onReset={() => setIsLiveSessionOpen(false)}
        >
          <Suspense fallback={null}>
            <LiveSessionModal
              isOpen={isLiveSessionOpen}
              parties={parties}
              activePartyId={liveSessionPartyId}
              currentUserId={user?.id}
              onPartyChange={(newId) => setLiveSessionPartyId(newId)}
              onClose={() => setIsLiveSessionOpen(false)}
            />
          </Suspense>
        </AppErrorBoundary>
      )}

      {/* Modal de Gestión de Partys (CRUD, Enlaces de Invitación y Lanzador) */}
      {isPartiesModalOpen && (
        <AppErrorBoundary
          sectionName={t('app.sections.partyManager', 'Gestor de Partys')}
          onReset={() => setIsPartiesModalOpen(false)}
        >
          <Suspense fallback={null}>
            <PartyManagerModal
              isOpen={isPartiesModalOpen}
              parties={parties}
              creatures={creatures}
              currentUserId={user?.id}
              currentUserDisplayName={user?.globalNickname || user?.displayName}
              onClose={() => setIsPartiesModalOpen(false)}
              onPartyCreated={(newParty) => {
                setParties((prev) => [newParty, ...prev.filter((p) => p.id !== newParty.id)]);
              }}
              onPartyUpdated={(updatedParty) => {
                setParties((prev) => prev.map((p) => (p.id === updatedParty.id ? updatedParty : p)));
              }}
              onPartyDeleted={(deletedId) => {
                setParties((prev) => prev.filter((p) => p.id !== deletedId));
              }}
              onOpenLiveSession={(partyId) => {
                setLiveSessionPartyId(partyId);
                setIsLiveSessionOpen(true);
              }}
            />
          </Suspense>
        </AppErrorBoundary>
      )}

      {/* Modal de Onboarding con Enlace de Invitación de Party */}
      {isOnboardingModalOpen && (
        <AppErrorBoundary
          sectionName={t('app.sections.partyOnboarding', 'Invitación de Party')}
          onReset={() => setIsOnboardingModalOpen(false)}
        >
          <Suspense fallback={null}>
            <PartyOnboardingModal
              isOpen={isOnboardingModalOpen}
              inviteToken={inviteToken}
              onClose={() => {
                setIsOnboardingModalOpen(false);
                const url = new URL(window.location.href);
                url.searchParams.delete('inviteToken');
                url.searchParams.delete('joinToken');
                window.history.replaceState({}, '', url.toString());
              }}
              onJoinedSuccess={(joinedParty) => {
                setParties((prev) => [joinedParty, ...prev.filter((p) => p.id !== joinedParty.id)]);
                setLiveSessionPartyId(joinedParty.id);
                setIsLiveSessionOpen(true);
              }}
            />
          </Suspense>
        </AppErrorBoundary>
      )}

      {/* Modal de Botín de Grupo (Stash, Fondos y Cola de Fabricación) */}
      {isStashModalOpen && (
        <AppErrorBoundary
          sectionName={t('app.sections.partyStash', 'Botín del Grupo')}
          onReset={() => setIsStashModalOpen(false)}
        >
          <Suspense fallback={null}>
            <PartyStashModal
              isOpen={isStashModalOpen}
              parties={parties}
              partyId={liveSessionPartyId || (parties.length > 0 ? parties[0].id : '')}
              partyName={parties.find((p) => p.id === liveSessionPartyId)?.name || (parties.length > 0 ? parties[0].name : 'Party')}
              onPartySelect={(selectedId) => setLiveSessionPartyId(selectedId)}
              onClose={() => setIsStashModalOpen(false)}
            />
          </Suspense>
        </AppErrorBoundary>
      )}

      <footer
        style={{
          display: 'flex',
          justifyContent: 'flex-end',
          alignItems: 'center',
          paddingTop: '0.5rem',
          borderTop: '1px solid var(--border-subtle)',
        }}
      >
        <ServerStatusBadge />
      </footer>
    </div>
  );
}

export function App() {
  return (
    <AppErrorBoundary>
      <GoogleOAuthProvider clientId={GOOGLE_CLIENT_ID}>
        <ToastProvider>
          <ConfirmProvider>
            <AuthProvider>
              <AppContent />
            </AuthProvider>
          </ConfirmProvider>
        </ToastProvider>
      </GoogleOAuthProvider>
    </AppErrorBoundary>
  );
}

export default App;

