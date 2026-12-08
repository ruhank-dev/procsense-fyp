"""prepared_case: generated cases built ahead for a person (DT-327). Additive: a new table, nothing existing changes.

Revision ID: 0012
Revises: 0011
Create Date: 2026-12-08 00:00:00+00:00
"""
from alembic import op
import sqlalchemy as sa
from sqlalchemy.dialects import postgresql

revision = '0012'
down_revision = '0011'
branch_labels = None
depends_on = None


def upgrade() -> None:
    op.create_table('prepared_case',
    sa.Column('id', sa.UUID(), nullable=False),
    sa.Column('user_id', sa.UUID(), nullable=False),
    sa.Column('scenario', sa.String(length=8), nullable=False),
    sa.Column('level', sa.String(length=16), nullable=False),
    sa.Column('mode', sa.String(length=16), nullable=False),
    sa.Column('package_hash', sa.String(length=64), nullable=False),
    sa.Column('case_id', sa.String(length=64), nullable=False),
    sa.Column('spine', sa.String(length=64), nullable=False),
    sa.Column('fingerprint', sa.String(length=128), nullable=False),
    sa.Column('modules', postgresql.JSONB(astext_type=sa.Text()), nullable=False),
    sa.Column('focus', postgresql.JSONB(astext_type=sa.Text()), nullable=False),
    sa.Column('created_at', sa.DateTime(timezone=True), server_default=sa.text('now()'), nullable=False),
    sa.Column('served_at', sa.DateTime(timezone=True), nullable=True),
    sa.ForeignKeyConstraint(['user_id'], ['profile.user_id'], name=op.f('fk_prepared_case_user_id_profile')),
    sa.ForeignKeyConstraint(['package_hash'], ['scenario_package.hash'], name=op.f('fk_prepared_case_package_hash_scenario_package')),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_prepared_case'))
    )
    op.create_index('ix_prepared_case_user_key', 'prepared_case', ['user_id', 'scenario', 'level', 'mode', 'served_at'], unique=False)
    op.execute("ALTER TABLE prepared_case ENABLE ROW LEVEL SECURITY")
    op.execute("""
        DO $$
        BEGIN
            IF EXISTS (SELECT FROM pg_roles WHERE rolname = 'anon') THEN
                EXECUTE 'REVOKE ALL ON TABLE prepared_case FROM anon';
            END IF;
            IF EXISTS (SELECT FROM pg_roles WHERE rolname = 'authenticated') THEN
                EXECUTE 'REVOKE ALL ON TABLE prepared_case FROM authenticated';
            END IF;
        END
        $$
    """)


def downgrade() -> None:
    op.drop_index('ix_prepared_case_user_key', table_name='prepared_case')
    op.drop_table('prepared_case')
