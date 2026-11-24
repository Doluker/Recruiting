from contextlib import asynccontextmanager
from fastapi import FastAPI
from app.core.config import settings
from app.api.v1.router import api_router
from app.services.natasha_engine import NatashaEngine

@asynccontextmanager
async def lifespan(app: FastAPI):
    # При старте приложения инициализируем и прогреваем модели Natasha
    NatashaEngine.get_instance()
    yield

app = FastAPI(
    title=settings.PROJECT_NAME,
    version=settings.VERSION,
    lifespan=lifespan,
    docs_url="/docs",
    openapi_url="/openapi.json"
)

app.include_router(api_router, prefix=settings.API_V1_PREFIX)