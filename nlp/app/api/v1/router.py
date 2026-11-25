from fastapi import APIRouter
from app.api.v1.endpoints import anonymize, health, resume

api_router = APIRouter()
api_router.include_router(health.router, tags=["Health"])
api_router.include_router(anonymize.router, tags=["Anonymization"])
api_router.include_router(resume.router, prefix="/resume", tags=["Resume Parsing"])