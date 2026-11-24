from fastapi import APIRouter
from app.core.config import settings
from app.schemas.anonymization import HealthResponse

router = APIRouter()

@router.get("/health", response_model=HealthResponse, summary="Проверка работоспособности")
async def health_check():
    return HealthResponse(status="healthy", version=settings.VERSION)