import { describe, it, expect, beforeEach, vi } from 'vitest';
import { MessageRouterMessaging } from './MessageRouterMessaging';
import { MessageRouter } from "@morgan-stanley/composeui-messaging-client";
import { TopicMessageHandler } from "@morgan-stanley/composeui-messaging-abstractions";

describe('MessageRouterMessaging', () => {
    let mockMessageRouter: MessageRouter;
    let messaging: MessageRouterMessaging;

    beforeEach(() => {
        mockMessageRouter = {
            subscribe: vi.fn(),
            publish: vi.fn(),
            registerService: vi.fn(),
            invoke: vi.fn(),
            unregisterService: vi.fn()
        } as any;

        messaging = new MessageRouterMessaging(mockMessageRouter);
    });

    describe('subscribe', () => {
        it('should delegate subscribe to message router', async () => {
            const topic = 'test-topic';
            const handler: TopicMessageHandler = vi.fn();
            const unsubscribe = { unsubscribe: vi.fn() };
            
            (mockMessageRouter.subscribe as any).mockResolvedValue(unsubscribe);

            const result = await messaging.subscribe(topic, handler);

            expect(mockMessageRouter.subscribe).toHaveBeenCalledWith(topic, expect.any(Function));
            expect(result).toBe(unsubscribe);
        });

        it('should handle empty messages', async () => {
            const topic = 'test-topic';
            const handler = vi.fn();
            let storedCallback: Function = () => {};

            (mockMessageRouter.subscribe as any).mockImplementation((t: string, callback: Function) => {
                storedCallback = callback;
                return Promise.resolve({ unsubscribe: vi.fn() });
            });

            await messaging.subscribe(topic, handler);
            await storedCallback({ payload: null });

            expect(handler).not.toHaveBeenCalled();
        });
    });

    describe('caller context', () => {
        it('should pass the publisher context to the topic subscriber', async () => {
            const handler = vi.fn();
            const context = { sourceId: 'publisher-1', correlationId: 'corr-1' };
            let storedCallback: Function = () => {};

            (mockMessageRouter.subscribe as any).mockImplementation((t: string, callback: Function) => {
                storedCallback = callback;
                return Promise.resolve({ unsubscribe: vi.fn() });
            });

            await messaging.subscribe('test-topic', handler);
            await storedCallback({ payload: 'payload', context });

            expect(handler).toHaveBeenCalledWith('payload', { sourceId: 'publisher-1' });
            expect(handler.mock.calls[0][1]).not.toHaveProperty('correlationId');
        });

        it('should pass the publisher module identity to the topic subscriber', async () => {
            const handler = vi.fn();
            const context = { sourceId: 'publisher-1', sourceModuleId: 'module-1', sourceModuleInstanceId: 'instance-1', correlationId: 'corr-1' };
            let storedCallback: Function = () => {};

            (mockMessageRouter.subscribe as any).mockImplementation((t: string, callback: Function) => {
                storedCallback = callback;
                return Promise.resolve({ unsubscribe: vi.fn() });
            });

            await messaging.subscribe('test-topic', handler);
            await storedCallback({ payload: 'payload', context });

            expect(handler).toHaveBeenCalledWith('payload', {
                sourceId: 'publisher-1',
                sourceModuleId: 'module-1',
                sourceModuleInstanceId: 'instance-1'
            });
            expect(handler.mock.calls[0][1]).not.toHaveProperty('correlationId');
        });

        it('should pass the caller context to the service handler', async () => {
            const handler = vi.fn().mockResolvedValue('response');
            const context = { sourceId: 'caller-1', correlationId: 'corr-2' };
            let registeredHandler: Function | undefined;

            (mockMessageRouter.registerService as any).mockImplementation((name: string, callback: Function) => {
                registeredHandler = callback;
                return Promise.resolve();
            });

            await messaging.registerService('test-service', handler);
            const result = await registeredHandler!('endpoint', 'payload', context);

            expect(handler).toHaveBeenCalledWith('payload', { sourceId: 'caller-1' });
            expect(handler.mock.calls[0][1]).not.toHaveProperty('correlationId');
            expect(result).toBe('response');
        });

        it('should pass the caller module identity to the service handler', async () => {
            const handler = vi.fn().mockResolvedValue('response');
            const context = { sourceId: 'caller-1', sourceModuleId: 'module-2', sourceModuleInstanceId: 'instance-2', correlationId: 'corr-2' };
            let registeredHandler: Function | undefined;

            (mockMessageRouter.registerService as any).mockImplementation((name: string, callback: Function) => {
                registeredHandler = callback;
                return Promise.resolve();
            });

            await messaging.registerService('test-service', handler);
            await registeredHandler!('endpoint', 'payload', context);

            expect(handler).toHaveBeenCalledWith('payload', {
                sourceId: 'caller-1',
                sourceModuleId: 'module-2',
                sourceModuleInstanceId: 'instance-2'
            });
            expect(handler.mock.calls[0][1]).not.toHaveProperty('correlationId');
        });
    });

    describe('publish', () => {
        it('should delegate publish to message router', async () => {
            const topic = 'test-topic';
            const message = 'test-message';

            await messaging.publish(topic, message);

            expect(mockMessageRouter.publish).toHaveBeenCalledWith(topic, message);
        });
    });

    describe('registerService', () => {
        it('should delegate service registration to message router', async () => {
            const serviceName = 'test-service';
            const handler = vi.fn().mockResolvedValue('response');

            const disposable = await messaging.registerService(serviceName, handler);

            expect(mockMessageRouter.registerService).toHaveBeenCalledWith(
                serviceName,
                expect.any(Function)
            );

            expect(disposable).toBeDefined();
            expect(typeof disposable[Symbol.asyncDispose]).toBe('function');
        });

        it('should handle service calls correctly', async () => {
            const serviceName = 'test-service';
            const handler = vi.fn().mockResolvedValue('response');
            let registeredHandler: Function | undefined;

            (mockMessageRouter.registerService as any).mockImplementation((name: string, callback: Function) => {
                registeredHandler = callback;
                return Promise.resolve();
            });

            await messaging.registerService(serviceName, handler);
            
            if (!registeredHandler) {
                throw new Error('Handler was not registered');
            }

            const result = await registeredHandler('endpoint', 'payload', { sourceId: 'caller-1' });
            
            expect(handler).toHaveBeenCalledWith('payload', { sourceId: 'caller-1' });
            expect(result).toBe('response');
        });

        it('should handle null payload in service call', async () => {
            const serviceName = 'test-service';
            const handler = vi.fn().mockResolvedValue('response');
            let registeredHandler: Function | undefined;

            (mockMessageRouter.registerService as any).mockImplementation((name: string, callback: Function) => {
                registeredHandler = callback;
                return Promise.resolve();
            });

            await messaging.registerService(serviceName, handler);
            
            if (!registeredHandler) {
                throw new Error('Handler was not registered');
            }

            const result = await registeredHandler('endpoint', null, { sourceId: 'caller-1' });
            
            expect(handler).toHaveBeenCalledWith(null, { sourceId: 'caller-1' });
            expect(result).toBe('response');
        });
    });

    describe('invokeService', () => {
        it('should handle service invocation with payload', async () => {
            const serviceName = 'test-service';
            const payload = 'test-payload';
            const response = 'test-response';

            (mockMessageRouter.invoke as any).mockResolvedValue(response);

            const result = await messaging.invokeService(serviceName, payload);

            expect(mockMessageRouter.invoke).toHaveBeenCalledWith(serviceName, payload);
            expect(result).toBe(response);
        });

        it('should handle service invocation without payload', async () => {
            const serviceName = 'test-service';
            const response = 'test-response';

            (mockMessageRouter.invoke as any).mockResolvedValue(response);

            const result = await messaging.invokeService(serviceName);

            expect(mockMessageRouter.invoke).toHaveBeenCalledWith(serviceName);
            expect(result).toBe(response);
        });

        it('should handle null response', async () => {
            const serviceName = 'test-service';

            (mockMessageRouter.invoke as any).mockResolvedValue(null);

            const result = await messaging.invokeService(serviceName, 'payload');

            expect(result).toBeNull();
        });
    });

    describe('AsyncDisposableWrapper', () => {
        it('should unregister service on dispose', async () => {
            const serviceName = 'test-service';
            const handler = vi.fn();

            const disposable = await messaging.registerService(serviceName, handler);
            await disposable[Symbol.asyncDispose]();

            expect(mockMessageRouter.unregisterService).toHaveBeenCalledWith(serviceName);
        });
    });
});
