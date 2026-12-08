"""scenario_package.issued: true for a package this service built for an assessment (ADR-0033); only such a package may be used in an assessment. Additive: existing rows get false and nothing else changes.

Revision ID: 0011
Revises: 0010
Create Date: 2026-12-08 00:00:00+00:00
"""
from alembic import op
import sqlalchemy as sa

revision = '0011'
down_revision = '0010'
branch_labels = None
depends_on = None


def upgrade() -> None:
    op.add_column('scenario_package', sa.Column('issued', sa.Boolean(), server_default=sa.text('false'), nullable=False))


def downgrade() -> None:
    op.drop_column('scenario_package', 'issued')
